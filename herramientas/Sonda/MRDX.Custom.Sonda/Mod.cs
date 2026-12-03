using System.Diagnostics;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MRDX.Base.Mod.Interfaces;
using MRDX.Custom.Sonda.Configuration;
using MRDX.Custom.Sonda.Template;
using Reloaded.Mod.Interfaces;

namespace MRDX.Custom.Sonda;

/// <summary>
///     Sonda de desarrollo: puntos de interrupción por hardware (registros de depuración DR0-DR3 de la CPU) sobre el
///     inventario (exe+0x379458, 20 lugares de 4 bytes, fin = 0xB2) y la capacidad del depósito (exe+0x3791D9).
///     Cada vez que una instrucción lee o escribe esas direcciones, la CPU lanza una excepción de paso único; un
///     manejador de excepciones vectorizado anota la dirección de la instrucción y sigue. Se registra cada dirección
///     nueva con la hora, para cruzarla con lo que el jugador hacía (abrir el laboratorio, el menú de objetos, la tienda).
/// </summary>
public unsafe class Mod : ModBase
{
    private const uint Inventario = 0x379458, Capacidad = 0x3791D9;

    private readonly ILogger _logger = null!;
    private readonly IModConfig _modConfig = null!;
    private static nint _exeBase;

    // Búfer circular que llena el manejador (sin reservar memoria): (EIP, registro DR, ESP[0]).
    private const int Slots = 4096;
    private static uint* _buf;
    private static int _index;
    private int _read;
    private readonly Dictionary<uint, int> _vistas = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private nint _vectored;
    private readonly uint _ctxFlags = 0x00010010; // CONTEXT_i386 | CONTEXT_DEBUG_REGISTERS

    public Mod(ModContext context)
    {
        _logger = context.Logger;
        _modConfig = context.ModConfig;
        if (!context.Configuration.Enabled) return;
        // Copia del registro en un archivo, en la carpeta de configuración del mod (dentro del Reloaded-II que se use).
        try
        {
            var dir = context.ModLoader.GetModConfigDirectory(_modConfig.ModId);
            Directory.CreateDirectory(dir);
            _archivo = Path.Combine(dir, $"sonda-{DateTime.Now:yyyyMMdd-HHmmss}.log");
            _dirVolcado = dir;
        }
        catch
        {
            _archivo = null;
        }

        _exeBase = Process.GetCurrentProcess().MainModule!.BaseAddress;
        _buf = (uint*)NativeMemory.AllocZeroed(Slots * 3 * sizeof(uint));
        _vectored = AddVectoredExceptionHandler(1, (nint)(delegate* unmanaged[Stdcall]<ExceptionPointers*, int>)&Handler);

        IGame? game = null;
        context.ModLoader.GetController<IGame>()?.TryGetTarget(out game);
        if (game != null) game.OnGameSceneChanged += escena => Log($"Escena: {escena}", Color.Cyan);

        new Thread(Bucle) { IsBackground = true, Name = "Sonda" }.Start();
        new Thread(Teclas) { IsBackground = true, Name = "Sonda F9" }.Start();
        Log("Sonda activa (sesión 9): vigila quién escribe la cantidad y los precios del shop; F9 copia .data; F10 en el shop anota la lista.", Color.LightGreen);
    }

    public Mod()
    {
    }

    // ------------------------------------------------------------------

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Handler(ExceptionPointers* p)
    {
        const uint SingleStep = 0x80000004;
        if (p->Record->Code != SingleStep) return 0; // EXCEPTION_CONTINUE_SEARCH
        var ctx = (byte*)p->Context;
        var dr6 = *(uint*)(ctx + 0x14);
        if ((dr6 & 0xF) == 0) return 0; // no fue uno de los nuestros
        var eip = *(uint*)(ctx + 0xB8);
        var esp = *(uint*)(ctx + 0xC4);
        var i = Interlocked.Increment(ref _index) - 1;
        var s = (i & (Slots - 1)) * 3;
        _buf[s] = eip;
        _buf[s + 1] = dr6 & 0xF;
        _buf[s + 2] = *(uint*)esp; // lo que está arriba de la pila (a veces una dirección de retorno)
        *(uint*)(ctx + 0x14) = 0; // limpiar DR6
        return -1; // EXCEPTION_CONTINUE_EXECUTION
    }

    // Sesión 5 (comida del mes): filas de Tablets en tabla + 0x122C y su ficha; ver la historia del repo.
    // Sesión 6: la reacción al dar un objeto. En la tabla de objetos (puntero exe+0x36E294), la ficha de cada objeto
    // tiene 8 bytes y el byte 6 es el índice de su registro de efectos; los registros están en tabla + 0x590
    // (desplazamientos de 4 bytes por índice) y cada entrada es [tipo u16, índice u16, parámetro u16, valor u16]
    // hasta FFFF. La reacción es la entrada de tipo 5 y su parámetro es la animación (Smoked Snake 27, Apple Cake 25,
    // Star Prune 25). Se vigilan esas tres entradas y el índice de registro de Smoked Snake, para encontrar la
    // instrucción que lee la reacción al darle el objeto (y, desde ahí, dónde guarda la animación que eligió).
    // Usar con la "prueba de reacciones" de ItemTolerance DESACTIVADA (esa prueba cambia a qué registro apuntan).
    private const uint PunteroTabla = 0x36E294;
    private const uint DesdeTablaARegistros = 0x590;
    private static readonly (uint Objeto, ushort Reaccion, string Nombre)[] Vigilados =
        [(16, 27, "Smoked Snake"), (17, 25, "Apple Cake"), (25, 25, "Star Prune")];

    private uint[]? Direcciones(out string detalle)
    {
        detalle = "";
        var tabla = *(uint*)(_exeBase + PunteroTabla);
        if (tabla == 0) return null;
        var efectos = tabla + DesdeTablaARegistros;
        var dr = new List<uint>();
        var partes = new List<string>();
        foreach (var (obj, reac, nombre) in Vigilados)
        {
            var idx = ((byte*)tabla)[obj * 8 + 6];
            var reg = efectos + *(uint*)(efectos + idx * 4u);
            uint? param = null;
            for (var k = 0u; k < 10 * 8 && *(ushort*)(reg + k) != 0xFFFF; k += 8)
                if (*(ushort*)(reg + k) == 5) param = reg + k + 4;
            if (param == null || *(ushort*)param.Value != reac)
            {
                detalle = $"tabla de objetos en {Rel(tabla)}, pero {nombre} no tiene la reacción {reac} donde se esperaba " +
                          $"(registro {idx} en {Rel(reg)}); ¿está activada la prueba de reacciones de ItemTolerance?";
                return null;
            }

            dr.Add(param.Value & ~3u);
            partes.Add($"DR{dr.Count - 1}: reacción de {nombre} (#{obj}, registro {idx}) en {Rel(param.Value)}");
        }

        var ficha = tabla + Vigilados[0].Objeto * 8 + 6;
        dr.Add(ficha & ~3u);
        partes.Add($"DR3: índice de registro de {Vigilados[0].Nombre} en {Rel(ficha)}");
        detalle = $"tabla de objetos {Rel(tabla)}, registros {Rel(efectos)}. " + string.Join("; ", partes) +
                  ". Dar Smoked Snake, Apple Cake o Star Prune y anotar la hora.";
        return dr.ToArray();
    }

    // Sesión 7: copia de la imagen del exe en memoria (ya descifrada) a un archivo, para desensamblarla fuera del
    // juego y encontrar la función que aplica los efectos de un objeto (la que usan dar un objeto y darle uno que pide).
    private string? _dirVolcado;

    private void Volcar()
    {
        try
        {
            var mod = Process.GetCurrentProcess().MainModule!;
            var tam = mod.ModuleMemorySize;
            var ruta = Path.Combine(_dirVolcado!, $"mf2-imagen-base{(long)_exeBase:X8}.bin");
            if (File.Exists(ruta)) return;
            var pagina = (byte*)NativeMemory.Alloc(0x1000);
            var buf = new byte[0x1000];
            using (var fs = File.Create(ruta + ".tmp"))
                for (var off = 0; off < tam; off += 0x1000)
                {
                    var ok = ReadProcessMemory(GetCurrentProcess(), _exeBase + off, pagina, 0x1000, out _);
                    if (ok) new ReadOnlySpan<byte>(pagina, 0x1000).CopyTo(buf);
                    else Array.Clear(buf);
                    fs.Write(buf, 0, buf.Length);
                }

            NativeMemory.Free(pagina);
            File.Move(ruta + ".tmp", ruta, true);
            Log($"Imagen del exe copiada: {ruta} ({tam / 1024} KB, base 0x{(long)_exeBase:X8}).", Color.LightGreen);
        }
        catch (Exception e)
        {
            Log($"No se pudo copiar la imagen del exe: {e.Message}", Color.Red);
        }
    }

    // Sesión 8 (3/12): F9 copia la sección .data del exe (exe+0x2DA000, 0x1B1CAD0 bytes) a data-N-hora.bin, para
    // comparar el estado fuera y dentro de la tienda (lista de objetos que vende, evento de descuentos).
    private const int DataOff = 0x2DA000, DataTam = 0x1B1CAD0;
    private int _volcadosData;

    private void Teclas()
    {
        while (true)
        {
            Thread.Sleep(100);
            if ((GetAsyncKeyState(0x79) & 1) != 0) BuscarTienda(); // VK_F10
            if ((GetAsyncKeyState(0x78) & 1) == 0 || _dirVolcado == null) continue; // VK_F9
            try
            {
                var ruta = Path.Combine(_dirVolcado, $"data-{++_volcadosData}-{DateTime.Now:HHmmss}.bin");
                var pagina = (byte*)NativeMemory.Alloc(0x1000);
                var buf = new byte[0x1000];
                using (var fs = File.Create(ruta))
                    for (var off = 0; off < DataTam; off += 0x1000)
                    {
                        var n = Math.Min(0x1000, DataTam - off);
                        if (ReadProcessMemory(GetCurrentProcess(), _exeBase + DataOff + off, pagina, n, out _))
                            new ReadOnlySpan<byte>(pagina, n).CopyTo(buf);
                        else Array.Clear(buf);
                        fs.Write(buf, 0, n);
                    }

                NativeMemory.Free(pagina);
                Log($"F9: copia de .data {_volcadosData} en {Path.GetFileName(ruta)} (base 0x{(long)_exeBase:X8}).", Color.LightGreen);
            }
            catch (Exception e)
            {
                Log($"F9: no se pudo copiar .data: {e.Message}", Color.Red);
            }
        }
    }

    // Sesión 8: F10 (con la lista del shop en pantalla) busca en toda la memoria la lista que vende la tienda en la
    // grabación de prueba (Mango 14, Candy 15, Smoked Snake 16, Apple Cake 17, Mint Leaf 18, Powder 19, Sweet Jellies
    // 20, Sour Jellies 21, Nuts Oil 23, Star Prune 25) como bytes con cualquier separación de 1 a 64, y pone los
    // puntos de interrupción en las primeras 4 que encuentra: al salir y volver a entrar al shop se anota el código
    // que arma la lista.
    private static readonly byte[] ListaTienda = [14, 15, 16, 17, 18, 19, 20, 21, 23, 25];
    private static volatile uint[]? _drTienda;

    private void BuscarTienda()
    {
        try
        {
            Log("F10: buscando la lista del shop en la memoria…", Color.Cyan);
            var hallados = new List<(uint Dir, int Paso)>();
            var info = new MemoryBasicInformation();
            nint dir = 0x10000;
            var mios = new HashSet<nint>();
            while (dir < unchecked((nint)0x7FFF0000) && hallados.Count < 40)
            {
                if (VirtualQuery(dir, ref info, sizeof(MemoryBasicInformation)) == 0) break;
                var tam = (long)info.RegionSize;
                var legible = info.State == 0x1000 && (info.Protect & 0x100) == 0 && (info.Protect & 0x66) != 0; // COMMIT, sin GUARD, R/RW/WC/XR/XRW
                if (legible && tam < 0x20000000)
                {
                    var p = (byte*)info.BaseAddress;
                    var span = new ReadOnlySpan<byte>(p, (int)tam);
                    var i = 0;
                    while (hallados.Count < 40)
                    {
                        var k = span[i..].IndexOf((byte)14);
                        if (k < 0) break;
                        i += k;
                        for (var paso = 1; paso <= 64; paso++)
                        {
                            if (i + paso * (ListaTienda.Length - 1) >= span.Length) break;
                            var ok = true;
                            for (var n = 1; n < ListaTienda.Length && ok; n++) ok = span[i + paso * n] == ListaTienda[n];
                            if (ok) hallados.Add(((uint)(nint)(p + i), paso));
                        }

                        i++;
                    }
                }

                dir = info.BaseAddress + (nint)Math.Max(tam, 0x1000);
            }

            foreach (var (d, paso) in hallados)
            {
                var b = (byte*)d;
                var bytes = string.Join(" ", Enumerable.Range(-8, 8 + paso * 14).Select(x => b[x].ToString("X2")));
                Log($"F10: lista en {Rel(d)} cada {paso} bytes: {bytes}", Color.Yellow);
            }

            if (hallados.Count == 0)
            {
                Log("F10: no se encontró la lista del shop.", Color.Orange);
                return;
            }

            // Vistas el 3/12: la lista como uint32 (14 objetos, dos copias) y como bytes precedidos de la cantidad (10).
            var buenas = hallados.Where(h => h.Paso == 4 && ((byte*)h.Dir)[1] == 0 && ((byte*)h.Dir)[2] == 0 && ((byte*)h.Dir)[3] == 0)
                .Concat(hallados.Where(h => h.Paso == 1)).ToList();
            if (buenas.Count == 0) buenas = hallados;
            // El menú tiene la lista en obj+0x5C y su contexto en [[obj+0x44]+4] (+0x2B98 lista, +0x2BF0 cantidad,
            // +0x2BF2 palabras por lugar): se anotan para ver de dónde sale la lista y los precios.
            foreach (var (d, _) in buenas.Where(h => h.Paso == 4))
            {
                try
                {
                    var obj = d - 0x5C;
                    if (Leer(obj, 0x60) is not { } o) continue;
                    var campos = string.Join(" ", Enumerable.Range(0, 0x18).Select(k => BitConverter.ToUInt32(o, k * 4).ToString("X")));
                    Log($"F10: menú 0x{obj:X8}: {campos}", Color.Cyan);
                    var ctx = BitConverter.ToUInt32(o, 0x44);
                    if (Leer(ctx, 8) is not { } c) continue;
                    var x = BitConverter.ToUInt32(c, 4);
                    if (Leer(x + 0x2B98, 0xA8) is not { } b) continue;
                    Log($"F10: contexto 0x{ctx:X8} → 0x{x:X8} ({Rel(x)}). +2B98..+2C40: " +
                        string.Join(" ", b.Select(v => v.ToString("X2"))), Color.Cyan);
                }
                catch (Exception e)
                {
                    Log($"F10: no se pudo leer el menú: {e.Message}", Color.Orange);
                }
            }

            _drTienda = buenas.Take(4).Select(h => h.Dir & ~3u).Concat(Enumerable.Repeat(0u, 4)).Take(4).ToArray();
            Log($"F10: {hallados.Count} encontradas; puntos de interrupción en {string.Join(", ", _drTienda.Where(x => x != 0).Select(x => Rel(x)))}. " +
                "Salí del shop y volvé a entrar.", Color.LightGreen);
        }
        catch (Exception e)
        {
            Log($"F10: error: {e.Message}", Color.Red);
        }
    }

    private static byte[]? Leer(uint dir, int n)
    {
        var b = new byte[n];
        fixed (byte* p = b)
            return ReadProcessMemory(GetCurrentProcess(), (nint)dir, p, n, out var leidos) && leidos == n ? b : null;
    }

    private void Bucle()
    {
        Thread.Sleep(5000); // que el juego termine de arrancar
        if (_dirVolcado != null) Volcar();
        var ctx = (byte*)NativeMemory.AlignedAlloc(0x2CC + 16, 16);
        uint[]? dr = null;
        // L0-L3 activados; RW = 11 (lectura o escritura) o 01 (solo escritura); LEN = 11 (4 bytes).
        const uint dr7Rw = 0x55 | (0xFu << 16) | (0xFu << 20) | (0xFu << 24) | (0xFu << 28);
        const uint dr7W = 0x55 | (0xDu << 16) | (0xDu << 20) | (0xDu << 24) | (0xDu << 28);
        // Sesión 9: hasta que F10 elija otras, solo escrituras en el bloque del shop de X = 0x7768C0: cantidad de objetos
        // a la venta (+0x2BF0) y precios por lugar (+0x2BF2, u16): lugares 1-2, 7-8 y 15-16. Así se anota el código que
        // los cambia al cargar, al pasar la semana, al aparecer un objeto nuevo o con el evento de descuentos.
        var x = (uint)(_exeBase + (0x7768C0 - 0x400000));
        var porDefecto = new[] { x + 0x2BF0, x + 0x2BF4, x + 0x2C00, x + 0x2C10 };
        Log($"Vigilando escrituras del shop en {string.Join(", ", porDefecto.Select(d => Rel(d)))}.", Color.LightGreen);
        var mio = GetCurrentThreadId();
        var armados = new HashSet<uint>();

        while (true)
        {
            if (_drTienda is { } nuevas && !ReferenceEquals(nuevas, dr))
            {
                dr = nuevas;
                armados.Clear();
            }

            dr ??= porDefecto;
            var dr7 = ReferenceEquals(dr, porDefecto) ? dr7W : dr7Rw;

            try
            {
                foreach (ProcessThread t in Process.GetCurrentProcess().Threads)
                {
                    var id = (uint)t.Id;
                    if (id == mio || armados.Contains(id)) continue;
                    var h = OpenThread(0x0002 | 0x0008 | 0x0010, false, id); // SUSPEND_RESUME | GET_CONTEXT | SET_CONTEXT
                    if (h == 0) continue;
                    if (SuspendThread(h) != uint.MaxValue)
                    {
                        NativeMemory.Clear(ctx, 0x2CC);
                        *(uint*)ctx = _ctxFlags;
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
            catch (Exception e)
            {
                Log($"Error armando hilos: {e.Message}", Color.Red);
            }

            Vaciar();
            Thread.Sleep(500);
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
            var cual = _buf[s + 1];
            var pila = _buf[s + 2];
            _vistas.TryGetValue(eip, out var n);
            _vistas[eip] = n + 1;
            if (n == 0)
                Log($"[{_clock.Elapsed:mm\\:ss\\.f}] NUEVA lectura/escritura en {Rel(eip)} (DR{Bits(cual)}), pila {Rel(pila)}",
                    Color.Yellow);
            if (n < 3 && Leer((uint)(_exeBase + (0x7768C0 - 0x400000) + 0x2BF0), 0x2A) is { } b)
                Log($"   shop: cantidad {b[0]}, precios {string.Join(" ", Enumerable.Range(0, 20).Select(k => BitConverter.ToUInt16(b, 2 + k * 2)))}",
                    Color.Cyan);
        }
    }

    private static string Bits(uint b) => string.Join(",", Enumerable.Range(0, 4).Where(i => (b & (1u << i)) != 0));

    // Dirección como la usamos en el desensamblado (base estática 0x400000).
    private static string Rel(uint a)
    {
        var off = (long)a - _exeBase;
        return off is >= 0 and < 0x2000000 ? $"0x{0x400000 + off:X6}" : $"0x{a:X8}";
    }

    private string? _archivo;

    private void Log(string msg, Color? color = null)
    {
        _logger.WriteLine($"[Sonda] {msg}", color ?? Color.White);
        try
        {
            if (_archivo != null) File.AppendAllText(_archivo, $"{DateTime.Now:HH:mm:ss.fff} {msg}{Environment.NewLine}");
        }
        catch
        {
            // sin archivo: queda la consola
        }
    }

    // ------------------------------------------------------------------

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
    [DllImport("user32")] private static extern short GetAsyncKeyState(int key);
    [DllImport("kernel32")] private static extern bool ReadProcessMemory(nint process, nint address, byte* buffer, nint size, out nint read);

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
}
