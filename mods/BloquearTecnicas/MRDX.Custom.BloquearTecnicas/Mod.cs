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
///     2. Si la encuentra y "Dejar una sola técnica" está activado, apaga todos los bits menos uno en esa copia: si en la
///        pelea el monstruo usa solo esa técnica, la copia es la que lee la CPU.
///     3. Con "Vigilar lecturas", registros de depuración DR0-DR3: DR0 sobre la copia encontrada y DR1-DR3 sobre las
///        primeras posiciones de +0x192, para anotar qué instrucciones las leen (y quién arma la copia).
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
        public nint Copia; // dirección del u32 de técnicas de la copia encontrada
        public uint UltimoValor;
        public int Busquedas;
    }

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

        if (_config.Vigilar)
        {
            _buf = (uint*)NativeMemory.AllocZeroed(Slots * 3 * sizeof(uint));
            AddVectoredExceptionHandler(1, (nint)(delegate* unmanaged[Stdcall]<ExceptionPointers*, int>)&Handler);
        }

        new Thread(Bucle) { IsBackground = true, Name = "BloquearTecnicas" }.Start();
        Log($"Prueba activa (exe en 0x{_exeBase:X}). Buscar: {_config.Buscar}, una sola técnica: {_config.UnaSolaTecnica}, " +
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

                var b = _pendiente;
                if (b != null)
                {
                    var transcurrido = _clock.ElapsedMilliseconds - b.Inicio;
                    if (b.Copia == 0 && _config.Buscar && transcurrido < 20000 && b.Busquedas < 20)
                    {
                        b.Busquedas++;
                        Buscar(b);
                    }
                    else if (b.Copia != 0 && transcurrido < 300000)
                    {
                        var v = (uint)Marshal.ReadInt32(b.Copia);
                        if (v != b.UltimoValor)
                        {
                            Log($"[{transcurrido / 1000.0:0.0} s] la copia cambió: 0x{b.UltimoValor:X6} -> 0x{v:X6}",
                                Color.Yellow);
                            b.UltimoValor = v;
                        }
                    }
                }

                if (_config.Vigilar)
                {
                    var tec = (uint)(_exeBase + (nint)MonstruoJugador + TecnicasEnMonstruo);
                    dr[0] = b?.Copia != null && b.Copia != 0 ? (uint)b.Copia & ~3u : tec + 12;
                    dr[1] = tec;
                    dr[2] = tec + 4;
                    dr[3] = tec + 8;
                    if (!dr.AsSpan().SequenceEqual(drAnterior))
                    {
                        armados.Clear();
                        dr.CopyTo(drAnterior, 0);
                        Log($"Vigilando: DR0 {Rel((nint)dr[0])} ({(b?.Copia != 0 && b != null ? "copia de combate" : "+0x19E")}), " +
                            $"DR1-3 técnicas del monstruo {Rel((nint)dr[1])}..{Rel((nint)dr[3] + 3)}");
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
            $"{hits.Count} coincidencias de los stats.");
        nint elegida = 0;
        foreach (var h in hits)
        {
            var desdeMonstruo = (long)h - propio;
            var desdeParent = (long)h - b.Parent;
            var u32 = (uint)Marshal.ReadInt32(h + DesdeVidaATecnicas);
            var tipo = u32 == b.MascaraId && b.MascaraId != 0 ? "COINCIDE por Id"
                : u32 == b.MascaraPosicion && b.MascaraPosicion != 0 ? "COINCIDE por posición" : "no coincide";
            var antes = Leer(h - 28, 64);
            Log($"  {Rel(h)} (desde monstruo {desdeMonstruo:+#;-#;0}, desde CCtrlBattle {desdeParent:+#;-#;0}): " +
                $"u32 en +16 = 0x{u32:X6} ({tipo})");
            Log($"    [-28..+36] {Hex(antes)}");

            // Otras ubicaciones cercanas donde aparezca alguna máscara.
            var cerca = Leer(h - 0x200, 0x404);
            for (var d = -0x200; d <= 0x200; d += 1)
            {
                if (d == DesdeVidaATecnicas) continue;
                var w = BitConverter.ToUInt32(cerca, d + 0x200);

                if ((w == b.MascaraId || w == b.MascaraPosicion) && w != 0 && (w & 0xFF000000) == 0)
                    Log($"    máscara 0x{w:X6} también en vida{d:+#;-#;0}", Color.Orange);
            }

            if (elegida == 0 && tipo.StartsWith("COINCIDE") && Math.Abs(desdeMonstruo) > 0x400)
                elegida = h + DesdeVidaATecnicas;
        }

        if (elegida == 0) return;
        b.Copia = elegida;
        b.UltimoValor = (uint)Marshal.ReadInt32(elegida);
        Log($"Copia de combate: técnicas en {Rel(elegida)} = 0x{b.UltimoValor:X6}.", Color.LightGreen);

        if (!_config.UnaSolaTecnica || b.UltimoValor == 0) return;
        var porId = b.UltimoValor == b.MascaraId;
        var bit = BitOperationsLowest(b.UltimoValor);
        var nueva = 1u << bit;
        Marshal.WriteInt32(elegida, (int)nueva);
        b.UltimoValor = nueva;
        var queda = b.Tecnicas.FirstOrDefault(t => porId ? t.Id == bit : t.Pos == bit);
        Log($"PRUEBA: el monstruo queda solo con la técnica {queda.Nombre} (bit {bit}) en esta batalla. " +
            "Si en la pelea usa únicamente esa, esta copia es la que lee la CPU.", Color.LightGreen);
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

    private static int BitOperationsLowest(uint v) => System.Numerics.BitOperations.TrailingZeroCount(v);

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
        var i = Interlocked.Increment(ref _index) - 1;
        var s = (i & (Slots - 1)) * 3;
        _buf[s] = eip;
        _buf[s + 1] = dr6 & 0xF;
        _buf[s + 2] = *(uint*)esp;
        *(uint*)(ctx + 0x14) = 0;
        return -1;
    }

    private static void Armar(uint[] dr, HashSet<uint> armados, uint mio)
    {
        const uint dr7 = 0x55 | (0xFu << 16) | (0xFu << 20) | (0xFu << 24) | (0xFu << 28);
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
            var s = (_read & (Slots - 1)) * 3;
            var eip = _buf[s];
            _vistas.TryGetValue(eip, out var n);
            _vistas[eip] = n + 1;
            if (n == 0)
                Log($"[{_clock.Elapsed:mm\\:ss\\.f}] NUEVA lectura/escritura en {Rel((nint)eip)} (DR{Bits(_buf[s + 1])}), " +
                    $"pila {Rel((nint)_buf[s + 2])}", Color.Yellow);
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
            if (_archivo != null) File.AppendAllText(_archivo, $"{DateTime.Now:HH:mm:ss.fff} {msg}{Environment.NewLine}");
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
