using System.Diagnostics;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MRDX.Base.Mod.Interfaces;
using MRDX.Custom.BloquearTecnicas.Configuration;
using MRDX.Custom.BloquearTecnicas.Template;
using Reloaded.Hooks.Definitions;
using Reloaded.Hooks.Definitions.Enums;
using Reloaded.Mod.Interfaces;

namespace MRDX.Custom.BloquearTecnicas;

/// <summary>
///     Bloquear técnicas (primer paso: prueba en desarrollo).
///     Objetivo de la feature: que la CPU no use en combate las técnicas que el jugador bloqueó, sin tocar el monstruo
///     guardado (opción A de la investigación). Para eso hay que ubicar la copia del monstruo que arma el juego para
///     pelear. Esta versión:
///     1. En <see cref="SetupCCtrlBattle" /> (MRDX Base) toma los stats y las técnicas aprendidas del monstruo del
///        jugador (exe+0x37667C, técnicas en +0x192: 24 pares [aprendida, usos] por posición) y busca en la memoria del
///        proceso los 12 bytes Vida/Fuerza/Defensa/Habilidad/Velocidad/Inteligencia. En el formato de 60 bytes de los
///        monstruos de torneo (IBattleMonsterData) las técnicas son un u32 16 bytes después de la Vida, con el bit N =
///        técnica con Id N del wz.bin. Anota cada coincidencia y si ese u32 coincide con las técnicas esperadas.
///     Resultado de 0.1.1 (10/12): ninguna copia tiene la máscara 16 bytes después de la vida. En memoria fija del exe
///     (0x76DFF4, monstruo-34440) hay un luchador con vida 202/202 que baja con los golpes; 24 bytes antes de los stats
///     tiene "01 06 18 15 01 06 18 12": parece la técnica elegida por distancia, por posición y por Id (0x18 = ninguna;
///     cuerpo a cuerpo 1, corta 6, media ninguna, larga Beam = posición 21 / Id 18).
///     2. 0.1.2: sigue los luchadores de memoria fija y anota cada byte que cambia en [-0x40..+0x60] durante la pelea.
///     3. Con "Vigilar", DR0/DR1 vigilan ESCRITURAS de esos 8 bytes y DR2/DR3 las de +0x192 (quién elige la técnica).
///     Todo queda en la consola y en bloquear-tecnicas-*.log, en la carpeta de configuración del mod.
/// </summary>
public unsafe class Mod : ModBase
{
    private const uint StaticBase = 0x400000;
    private const uint MonstruoJugador = 0x37667C; // exe + 0x37667C (comunidad: address_monster)
    private const int TecnicasEnMonstruo = 0x192; // 24 x [aprendida, usos]
    private const int DesdeVidaATecnicas = 16; // registro de 60 bytes: vida en 28, técnicas en 44

    private readonly ILogger _logger = null!;
    private readonly IModConfig _modConfig = null!;
    private Config _config = null!;
    private static nint _exeBase;
    private IGame? _game;
    private IAsmHook? _asmHook;
    private nint _slotParent; // ECX de la última llamada a SetupCCtrlBattle
    private nint _slotContador; // cantidad de llamadas
    private int _contadorVisto;
    private IAsmHook? _asmValida;
    private nint _slotCtrl; // [esp+8] de 0x493AA0 (objeto con la técnica elegida por distancia en +0x40)
    private nint _ctrlVisto;
    private byte[]? _ctrlAntes;
    private const uint ValidaTecnicas = 0x493AA0;

    // Mismo patrón que usa MRDX Base para SetupCCtrlBattle (fastcall, ECX = CCtrlBattle).
    private static readonly byte[] PatronSetup = [0x55, 0x8B, 0xEC, 0x83, 0xEC, 0x14, 0x53, 0x56, 0x8B, 0xF1, 0x57, 0x6A, 0x01];
    private string? _archivo;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    // Batalla pendiente de analizar (la marca el hook; la procesa el hilo de la prueba).
    private volatile Batalla? _pendiente;

    private sealed class Batalla
    {
        public nint Parent;
        public long Inicio;
        public byte[] Stats = new byte[12];
        public byte[] Aprendidas = new byte[48];
        public uint MascaraPosicion;
        public uint MascaraId;
        public List<(int Pos, int Id, string Nombre)> Tecnicas = new();
        public string Especie = "";
        public int Busquedas;
        public List<(nint Vida, byte[] Antes)> Seguidas = new(); // luchadores en memoria fija del exe
    }

    private const int VentanaDesde = -0x40, VentanaLargo = 0xA0;

    public Mod(ModContext context)
    {
        _logger = context.Logger;
        _modConfig = context.ModConfig;
        _config = context.Configuration;
        _exeBase = Process.GetCurrentProcess().MainModule!.BaseAddress;

        try
        {
            var dir = context.ModLoader.GetModConfigDirectory(_modConfig.ModId);
            Directory.CreateDirectory(dir);
            _archivo = Path.Combine(dir, $"bloquear-tecnicas-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        }
        catch
        {
            _archivo = null;
        }

        context.ModLoader.GetController<IGame>()?.TryGetTarget(out _game);
        if (context.Hooks == null || _game == null)
        {
            Log("No se encontró MRDX.Base.Mod.", Color.Red);
            return;
        }

        if (!_config.Buscar && !_config.Vigilar)
        {
            Log("Cargado (prueba desactivada).", Color.LightGreen);
            return;
        }

        // 0.1.1: en vez del hook en C# de MRDX Base (con él el juego se cerraba al entrar al torneo, error interno de
        // .NET 0x80131506), un hook en ensamblador que solo anota ECX y cuenta llamadas; el resto lo hace el hilo.
        var setup = BuscarEnExe(PatronSetup);
        if (setup == 0)
        {
            Log("No se encontró SetupCCtrlBattle en el exe (o aparece más de una vez): la prueba no se activa.", Color.Red);
            return;
        }

        _slotParent = Marshal.AllocHGlobal(8);
        _slotContador = _slotParent + 4;
        Marshal.WriteInt64(_slotParent, 0);
        string[] asm =
        [
            "use32",
            $"mov [0x{_slotParent:X}], ecx",
            $"inc dword [0x{_slotContador:X}]"
        ];
        _asmHook = context.Hooks.CreateAsmHook(asm, setup, AsmHookBehaviour.ExecuteFirst).Activate();
        Log($"SetupCCtrlBattle en {Rel(setup)}.");
        // 0.1.5: código de la CPU que elige la técnica (escribe ctrl+0x40 en 0x4992D7, lee "aprendida" en 0x499278 y
        // 0x4993B7; la llama 0x492194/0x4921CD), para desensamblarlo en la nube.
        foreach (var (desde, largo) in new (uint, int)[] { (0x499100, 0x380), (0x492100, 0x100) })
        {
            var cod = Leer(_exeBase + (nint)(desde - StaticBase), largo);
            Log($"Código 0x{desde:X6}:");
            for (var i = 0; i < largo; i += 32) Log($"  0x{desde + i:X6}: {Hex(cod[i..(i + 32)])}");
        }

        // 0.1.4: 0x493AA0(índice, ctrl) copia al luchador (+0x44 posición, +0x48 Id) la técnica elegida por distancia que
        // está en ctrl+0x40..0x43, si la especie la tiene y el monstruo la aprendió (+0x196 + pos*2 del monstruo). La CPU
        // elige antes, en ctrl+0x40: hay que encontrar quién escribe ahí. Se anota ctrl para vigilarlo.
        var valida = _exeBase + (nint)(ValidaTecnicas - StaticBase);
        var esperado = new byte[] { 0x55, 0x8B, 0xEC, 0x83, 0xEC, 0x08, 0x53, 0x56, 0x8B, 0x75, 0x0C };
        if (Leer(valida, esperado.Length).AsSpan().SequenceEqual(esperado))
        {
            _slotCtrl = Marshal.AllocHGlobal(4);
            Marshal.WriteInt32(_slotCtrl, 0);
            string[] asm2 = ["use32", "push eax", "mov eax, [esp+12]", $"mov [0x{_slotCtrl:X}], eax", "pop eax"];
            _asmValida = context.Hooks.CreateAsmHook(asm2, valida, AsmHookBehaviour.ExecuteFirst).Activate();
        }
        else
        {
            Log("0x493AA0 no es la función esperada: no se vigila ctrl.", Color.Red);
        }

        if (_config.Vigilar)
        {
            _buf = (uint*)NativeMemory.AllocZeroed(Slots * 4 * sizeof(uint));
            AddVectoredExceptionHandler(1, (nint)(delegate* unmanaged[Stdcall]<ExceptionPointers*, int>)&Handler);
        }

        new Thread(Bucle) { IsBackground = true, Name = "BloquearTecnicas" }.Start();
        Log($"Prueba activa (exe en 0x{_exeBase:X}). Buscar: {_config.Buscar}, " +
            $"vigilar: {_config.Vigilar}. Entrá a una batalla.", Color.LightGreen);
    }

    public Mod()
    {
    }

    public override void ConfigurationUpdated(Config configuration) => _config = configuration;

    // ------------------------------------------------------------------
    // Hook: el juego arma la batalla.
    // ------------------------------------------------------------------

    private static nint BuscarEnExe(byte[] patron)
    {
        var modulo = Process.GetCurrentProcess().MainModule!;
        var span = new ReadOnlySpan<byte>((void*)modulo.BaseAddress, modulo.ModuleMemorySize);
        var i = span.IndexOf(patron);
        if (i < 0 || span[(i + 1)..].IndexOf(patron) >= 0) return 0;
        return modulo.BaseAddress + i;
    }

    private void AlArmarBatalla(nuint parent)
    {
        try
        {
            var b = new Batalla { Parent = (nint)parent, Inicio = _clock.ElapsedMilliseconds };
            var m = _game!.Monster;
            var stats = new[] { m.Life, m.Power, m.Defense, m.Skill, m.Speed, m.Intelligence };
            for (var i = 0; i < 6; i++) BitConverter.GetBytes(stats[i]).CopyTo(b.Stats, i * 2);
            Marshal.Copy(_exeBase + (nint)MonstruoJugador + TecnicasEnMonstruo, b.Aprendidas, 0, 48);

            var breed = MonsterBreed.GetBreed(m.GenusMain, m.GenusSub)
                        ?? MonsterBreed.AllBreeds.Find(x => x.GenusMain == m.GenusMain && x.TechList.Count > 0);
            b.Especie = $"{m.GenusMain}/{m.GenusSub}";
            for (var p = 0; p < 24; p++)
            {
                if (b.Aprendidas[p * 2] == 0) continue;
                b.MascaraPosicion |= 1u << p;
                var t = breed?.TechList.FirstOrDefault(x => x.SlotPosition == p);
                if (t != null && t.Id < 32) b.MascaraId |= 1u << t.Id;
                b.Tecnicas.Add((p, t?.Id ?? -1, t?.Name ?? "?"));
            }

            Log($"=== Batalla armada: CCtrlBattle en {Rel((nint)parent)}, modo {Marshal.ReadInt16((nint)parent + 0x34)}. " +
                $"Monstruo {m.Name} ({b.Especie}), stats {string.Join("/", stats)}.", Color.Cyan);
            Log($"Técnicas aprendidas (+0x192): {Hex(b.Aprendidas)}");
            Log("  " + string.Join(", ", b.Tecnicas.Select(t => $"pos {t.Pos} = Id {t.Id} {t.Nombre}")) +
                $" | máscara por posición 0x{b.MascaraPosicion:X6}, por Id 0x{b.MascaraId:X6}");
            _pendiente = b;
        }
        catch (Exception e)
        {
            Log($"Error al armar la batalla: {e.Message}", Color.Red);
        }
    }

    // ------------------------------------------------------------------
    // Hilo de la prueba: busca la copia, aplica el experimento, arma los registros de depuración.
    // ------------------------------------------------------------------

    private void Bucle()
    {
        var armados = new HashSet<uint>();
        uint[] dr = new uint[4];
        var drAnterior = new uint[4];
        var mio = GetCurrentThreadId();

        while (true)
        {
            try
            {
                var contador = Marshal.ReadInt32(_slotContador);
                if (contador != _contadorVisto)
                {
                    _contadorVisto = contador;
                    AlArmarBatalla((nuint)(uint)Marshal.ReadInt32(_slotParent));
                }

                if (_slotCtrl != 0)
                {
                    var ctrl = (nint)Marshal.ReadInt32(_slotCtrl);
                    if (ctrl != 0 && ctrl != _ctrlVisto)
                    {
                        _ctrlVisto = ctrl;
                        _ctrlAntes = Leer(ctrl, 0x60);
                        Log($"ctrl (arg 2 de 0x493AA0) = {Rel(ctrl)}; +0x40..0x43 = {Hex(_ctrlAntes[0x40..0x44])}. [+0x00..+0x60]:");
                        for (var i = 0; i < 0x60; i += 32) Log($"    +{i:X2}: {Hex(_ctrlAntes[i..(i + 32)])}");
                    }
                    else if (ctrl != 0 && _ctrlAntes != null)
                    {
                        var ahora = Leer(ctrl, 0x60);
                        if (!ahora.AsSpan(0x40, 4).SequenceEqual(_ctrlAntes.AsSpan(0x40, 4)))
                            Log($"[{_clock.Elapsed:mm\\:ss\\.f}] ctrl+0x40: {Hex(_ctrlAntes[0x40..0x44])} -> {Hex(ahora[0x40..0x44])}");
                        _ctrlAntes = ahora;
                    }
                }

                var b = _pendiente;
                if (b != null)
                {
                    var transcurrido = _clock.ElapsedMilliseconds - b.Inicio;
                    if (b.Seguidas.Count == 0 && _config.Buscar && transcurrido < 20000 && b.Busquedas < 5)
                    {
                        b.Busquedas++;
                        Buscar(b);
                    }
                    else if (transcurrido < 300000)
                    {
                        Seguir(b, transcurrido);
                    }
                }

                if (_config.Vigilar)
                {
                    var tec = (uint)(_exeBase + (nint)MonstruoJugador + TecnicasEnMonstruo);
                    // DR0: escrituras en ctrl+0x40 (la elección de la CPU); DR1: escrituras en el luchador +0x44;
                    // DR2/DR3: LECTURAS de "aprendida" de las posiciones 0-1 y 6 (quién mira qué técnicas sabe).
                    var luchador = b != null && b.Seguidas.Count > 0 ? (uint)b.Seguidas.Last().Vida : 0;
                    dr[0] = _ctrlVisto != 0 ? (uint)_ctrlVisto + 0x40 : tec + 8;
                    dr[1] = luchador != 0 ? luchador - 24 : tec + 16;
                    dr[2] = tec;
                    dr[3] = tec + 12;
                    if (!dr.AsSpan().SequenceEqual(drAnterior))
                    {
                        armados.Clear();
                        dr.CopyTo(drAnterior, 0);
                        Log($"Vigilando escrituras: DR0 {Rel((nint)dr[0])}, DR1 {Rel((nint)dr[1])}, DR2 {Rel((nint)dr[2])}, DR3 {Rel((nint)dr[3])}");
                    }

                    Armar(dr, armados, mio);
                    Vaciar();
                }
            }
            catch (Exception e)
            {
                Log($"Error en la prueba: {e.Message}", Color.Red);
            }

            Thread.Sleep(100);
        }
    }

    private void Buscar(Batalla b)
    {
        var hits = BuscarEnMemoria(b.Stats, 40);
        var propio = _exeBase + (nint)MonstruoJugador;
        Log($"Búsqueda {b.Busquedas} ({(_clock.ElapsedMilliseconds - b.Inicio) / 1000.0:0.0} s): " +
            $"{hits.Count} coincidencias de los stats; se siguen las de memoria fija del exe.");
        foreach (var h in hits)
        {
            var off = (long)h - _exeBase;
            if (off is < 0 or >= 0x2000000) continue; // memoria dinámica: copias, no se siguen
            var desdeMonstruo = (long)h - propio;
            if (Math.Abs(desdeMonstruo) < 0x400) continue; // el monstruo guardado
            var ventana = Leer(h + VentanaDesde, VentanaLargo);
            Log($"  Luchador? stats en {Rel(h)} (desde monstruo {desdeMonstruo:+#;-#;0}). Ventana [{VentanaDesde}..+{VentanaLargo + VentanaDesde}]:");
            for (var i = 0; i < VentanaLargo; i += 32)
                Log($"    {i + VentanaDesde,4}: {Hex(ventana[i..Math.Min(i + 32, VentanaLargo)])}");
            b.Seguidas.Add((h, ventana));
        }

        if (b.Seguidas.Count > 0)
            Log("Desde ahora se anotan los bytes que cambian en esas ventanas (cada 0,1 s) durante la pelea.", Color.LightGreen);
    }

    private void Seguir(Batalla b, long transcurrido)
    {
        for (var k = 0; k < b.Seguidas.Count; k++)
        {
            var (vida, antes) = b.Seguidas[k];
            var ahora = Leer(vida + VentanaDesde, VentanaLargo);
            var cambios = new List<string>();
            for (var i = 0; i < VentanaLargo; i++)
                if (ahora[i] != antes[i])
                    cambios.Add($"{i + VentanaDesde}:{antes[i]:X2}>{ahora[i]:X2}");
            if (cambios.Count == 0) continue;
            Log($"[{transcurrido / 1000.0:0.0} s] {Rel(vida)}: {string.Join(" ", cambios.Take(48))}" +
                (cambios.Count > 48 ? $" (+{cambios.Count - 48})" : ""));
            b.Seguidas[k] = (vida, ahora);
        }
    }

    // Lectura que no rompe si la página no existe (lo que no se pudo leer queda en 0).
    private static byte[] Leer(nint addr, int n)
    {
        var r = new byte[n];
        fixed (byte* p = r)
        {
            if (!ReadProcessMemory(GetCurrentProcess(), addr, p, n, out _))
                for (var i = 0; i < n; i += 4)
                    ReadProcessMemory(GetCurrentProcess(), addr + i, p + i, Math.Min(4, n - i), out _);
        }

        return r;
    }


    private static List<nint> BuscarEnMemoria(byte[] patron, int max)
    {
        var hits = new List<nint>();
        var proceso = GetCurrentProcess();
        var info = new MemoryBasicInformation();
        var chunk = new byte[1 << 20];
        fixed (byte* pPatron = patron)
        fixed (byte* pChunk = chunk)
        {
            nint addr = 0x10000;
            while (addr < 0x7FFF0000 && VirtualQuery(addr, ref info, sizeof(MemoryBasicInformation)) != 0)
            {
                var size = info.RegionSize;
                var legible = info.State == 0x1000 && (info.Protect & 0x100) == 0 &&
                              (info.Protect & (0x04 | 0x08 | 0x40 | 0x80)) != 0;
                if (legible)
                {
                    for (nint off = 0; off < size; off += chunk.Length - patron.Length)
                    {
                        var n = (int)Math.Min(chunk.Length, size - off);
                        if (n < patron.Length) break;
                        if (!ReadProcessMemory(proceso, info.BaseAddress + off, pChunk, n, out var leidos)) continue;
                        var span = new ReadOnlySpan<byte>(pChunk, (int)leidos);
                        var desde = 0;
                        while (true)
                        {
                            var i = span[desde..].IndexOf(patron);
                            if (i < 0) break;
                            var h = info.BaseAddress + off + desde + i;
                            var propio = h == (nint)pPatron || (h >= (nint)pChunk && h < (nint)pChunk + chunk.Length);
                            if (!propio && !hits.Contains(h)) hits.Add(h);
                            if (hits.Count >= max) return hits;
                            desde += i + 1;
                        }

                        if (n < chunk.Length) break;
                    }
                }

                var siguiente = info.BaseAddress + size;
                if (siguiente <= addr) break;
                addr = siguiente;
            }
        }

        return hits;
    }

    // ------------------------------------------------------------------
    // Registros de depuración (igual que la Sonda).
    // ------------------------------------------------------------------

    private const int Slots = 4096;
    private static uint* _buf;
    private static int _index;
    private int _read;
    private readonly Dictionary<uint, int> _vistas = new();

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Handler(ExceptionPointers* p)
    {
        const uint SingleStep = 0x80000004;
        if (p->Record->Code != SingleStep) return 0;
        var ctx = (byte*)p->Context;
        var dr6 = *(uint*)(ctx + 0x14);
        if ((dr6 & 0xF) == 0) return 0;
        var eip = *(uint*)(ctx + 0xB8);
        var esp = *(uint*)(ctx + 0xC4);
        var ebp = *(uint*)(ctx + 0xB4);
        var i = Interlocked.Increment(ref _index) - 1;
        var s = (i & (Slots - 1)) * 4;
        _buf[s] = eip;
        _buf[s + 1] = dr6 & 0xF;
        _buf[s + 2] = *(uint*)esp;
        // Quién llamó a la función (si usa marco con EBP cerca de la pila).
        _buf[s + 3] = ebp >= esp && ebp - esp < 0x10000 ? *(uint*)(ebp + 4) : 0;
        *(uint*)(ctx + 0x14) = 0;
        return -1;
    }

    private static void Armar(uint[] dr, HashSet<uint> armados, uint mio)
    {
        const uint dr7 = 0x55 | (0xDu << 16) | (0xDu << 20) | (0xFu << 24) | (0xFu << 28); // DR0/DR1 escrituras, DR2/DR3 lecturas y escrituras
        var ctx = (byte*)NativeMemory.AlignedAlloc(0x2CC + 16, 16);
        try
        {
            foreach (ProcessThread t in Process.GetCurrentProcess().Threads)
            {
                var id = (uint)t.Id;
                if (id == mio || armados.Contains(id)) continue;
                var h = OpenThread(0x0002 | 0x0008 | 0x0010, false, id);
                if (h == 0) continue;
                if (SuspendThread(h) != uint.MaxValue)
                {
                    NativeMemory.Clear(ctx, 0x2CC);
                    *(uint*)ctx = 0x00010010;
                    if (GetThreadContext(h, ctx))
                    {
                        *(uint*)(ctx + 0x04) = dr[0];
                        *(uint*)(ctx + 0x08) = dr[1];
                        *(uint*)(ctx + 0x0C) = dr[2];
                        *(uint*)(ctx + 0x10) = dr[3];
                        *(uint*)(ctx + 0x18) = dr7;
                        if (SetThreadContext(h, ctx)) armados.Add(id);
                    }

                    ResumeThread(h);
                }

                CloseHandle(h);
            }
        }
        finally
        {
            NativeMemory.AlignedFree(ctx);
        }
    }

    private void Vaciar()
    {
        var hasta = Volatile.Read(ref _index);
        if (hasta - _read > Slots) _read = hasta - Slots;
        for (; _read < hasta; _read++)
        {
            var s = (_read & (Slots - 1)) * 4;
            var eip = _buf[s];
            _vistas.TryGetValue(eip, out var n);
            _vistas[eip] = n + 1;
            if (n == 0)
                Log($"[{_clock.Elapsed:mm\\:ss\\.f}] NUEVA lectura/escritura en {Rel((nint)eip)} (DR{Bits(_buf[s + 1])}), " +
                    $"pila {Rel((nint)_buf[s + 2])}, llamada desde {Rel((nint)_buf[s + 3])}", Color.Yellow);
        }
    }

    // ------------------------------------------------------------------

    private static string Bits(uint b) => string.Join(",", Enumerable.Range(0, 4).Where(i => (b & (1u << i)) != 0));

    private static string Hex(byte[] b) => BitConverter.ToString(b).Replace('-', ' ');

    private static string Rel(nint a)
    {
        var off = (long)a - _exeBase;
        return off is >= 0 and < 0x2000000 ? $"0x{StaticBase + off:X6}" : $"0x{(uint)a:X8}";
    }

    private void Log(string msg, Color? color = null)
    {
        _logger.WriteLine($"[BloquearTecnicas] {msg}", color ?? Color.White);
        try
        {
            if (_archivo != null) File.AppendAllText(_archivo, $"{DateTime.Now:HH:mm:ss.fff} {msg}{Environment.NewLine}", System.Text.Encoding.UTF8);
        }
        catch
        {
            // sin archivo: queda la consola
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExceptionRecord
    {
        public uint Code;
        public uint Flags;
        public nint Next;
        public nint Address;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExceptionPointers
    {
        public ExceptionRecord* Record;
        public void* Context;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryBasicInformation
    {
        public nint BaseAddress;
        public nint AllocationBase;
        public uint AllocationProtect;
        public nint RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [DllImport("kernel32")] private static extern nint AddVectoredExceptionHandler(uint first, nint handler);
    [DllImport("kernel32")] private static extern nint OpenThread(uint access, bool inherit, uint id);
    [DllImport("kernel32")] private static extern uint SuspendThread(nint h);
    [DllImport("kernel32")] private static extern uint ResumeThread(nint h);
    [DllImport("kernel32")] private static extern bool GetThreadContext(nint h, void* ctx);
    [DllImport("kernel32")] private static extern bool SetThreadContext(nint h, void* ctx);
    [DllImport("kernel32")] private static extern bool CloseHandle(nint h);
    [DllImport("kernel32")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32")] private static extern nint VirtualQuery(nint address, ref MemoryBasicInformation info, nint length);
    [DllImport("kernel32")] private static extern nint GetCurrentProcess();
    [DllImport("kernel32")] private static extern bool ReadProcessMemory(nint process, nint address, byte* buffer, nint size, out nint read);
}
