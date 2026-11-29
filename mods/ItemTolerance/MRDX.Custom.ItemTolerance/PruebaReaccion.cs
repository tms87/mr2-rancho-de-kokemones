using System.Drawing;
using System.Runtime.InteropServices;

namespace MRDX.Custom.ItemTolerance;

/// <summary>
///     Diagnóstico para la feature de consumibles (opción "Preparar prueba de reacciones", desactivada por defecto):
///     ¿se puede elegir la reacción del monstruo al darle un objeto?
///     En item_dat.bin cada objeto apunta a un registro de efectos ([tipo u16, índice u16, parámetro u16, valor u16]
///     hasta FFFF). La reacción es una entrada de tipo 5 cuyo parámetro es la animación: 25 se pone contento,
///     27 se arrepiente, 28 se enoja, 29 se decepciona, 31 se deprime (26 y 30 no las usa ningún objeto).
///     La prueba arma un registro propio por objeto (la reacción primero y después los efectos que ya tenía) y hace
///     que el objeto apunte a él. Solo actúa al cargar una grabación de competencia (ranuras 8 a 14).
/// </summary>
public unsafe partial class Mod
{
    // Reacciones a probar, en orden, sobre los primeros objetos de la lista que no compartan registro entre sí.
    // Al final, Smoked Snake (la suya es 27) y Apple Cake (25), para ver si se puede cambiar una que ya tienen.
    private static readonly ushort[] Reacciones = [25, 27, 28, 29, 31, 26, 30];

    // Consumibles que hoy solo hacen Stress -1 o Form chico (sin reacción propia).
    private static readonly uint[] CandidatosPrueba =
        [59, 60, 69, 61, 68, 107, 106, 58, 63, 64, 65, 67, 71, 72, 74, 76, 77, 78, 105, 108, 109, 110, 111, 112, 113];

    private static readonly (uint Objeto, ushort Reaccion)[] ReaccionesCambiadas = [(16, 25), (17, 28)];

    private const uint SmokedSnake = 16;
    private readonly System.Diagnostics.Stopwatch _pruebaReaccionReloj = new();
    private static byte* _registrosPrueba;

    private static string Bytes(byte* p, int n) => string.Join(" ", Enumerable.Range(0, n).Select(i => p[i].ToString("X2")));

    private void PrepararPruebaReacciones()
    {
        var tabla = TablaObjetos;
        if (tabla == null)
        {
            LogReaccion("Prueba de reacciones: no se encontró la tabla de objetos.", Color.Red);
            return;
        }

        var efectos = tabla + DeTablaAEfectos;
        byte* Registro(uint id) => efectos + *(uint*)(efectos + tabla[id * 8 + 6] * 4);

        // Plantilla de la entrada de reacción: la de Smoked Snake, tal cual.
        var snake = Registro(SmokedSnake);
        byte* plantilla = null;
        for (var k = 0; k < 8 * 8 && *(ushort*)(snake + k) != 0xFFFF; k += 8)
            if (*(ushort*)(snake + k) == 5) plantilla = snake + k;
        if (plantilla == null)
        {
            LogReaccion($"Prueba de reacciones: Smoked Snake no tiene entrada de reacción ({Bytes(snake, 40)}).", Color.Red);
            return;
        }

        LogReaccion($"Prueba de reacciones: entrada de reacción de Smoked Snake: {Bytes(plantilla, 8)}.", Color.Orange);

        // Un registro de 10 entradas por objeto (sobra: los del juego tienen hasta 8 más el fin).
        const int PorRegistro = 10 * 8;
        var elegidos = new List<(uint Objeto, ushort Reaccion)>();
        var usados = new HashSet<byte>();
        foreach (var c in CandidatosPrueba)
        {
            if (elegidos.Count == Reacciones.Length) break;
            if (usados.Add(tabla[c * 8 + 6])) elegidos.Add((c, Reacciones[elegidos.Count]));
        }

        foreach (var x in ReaccionesCambiadas)
            if (usados.Add(tabla[x.Objeto * 8 + 6])) elegidos.Add(x);
            else LogReaccion($"Prueba de reacciones: #{x.Objeto} {Objetos.NombreDe((int)x.Objeto)} comparte registro con otro elegido; no se prueba.", Color.Orange);

        if (_registrosPrueba == null) _registrosPrueba = (byte*)NativeMemory.AllocZeroed((nuint)(16 * PorRegistro));

        var inv = Inventario;
        for (var i = 0; i < Lugares; i++) inv[i] = Vacio;
        var n = 0;
        foreach (var (obj, reac) in elegidos)
        {
            var original = Registro(obj);
            var nuevo = _registrosPrueba + n * PorRegistro;
            var o = 0;
            Buffer.MemoryCopy(plantilla, nuevo, 8, 8);
            *(ushort*)(nuevo + 4) = reac;
            o += 8;
            for (var k = 0; k < 8 * 8 && *(ushort*)(original + k) != 0xFFFF; k += 8)
            {
                if (*(ushort*)(original + k) == 5) continue; // la reacción que tenía se reemplaza
                Buffer.MemoryCopy(original + k, nuevo + o, 8, 8);
                o += 8;
            }

            *(ushort*)(nuevo + o) = 0xFFFF;

            // El objeto pasa a usar un índice de registro propio: se reusa el suyo cambiando a dónde apunta.
            // Si otro objeto que no está en la prueba lo comparte, también cambia (solo en esta ranura de competencia).
            var idx = tabla[obj * 8 + 6];
            var comparten = Enumerable.Range(0, Vacio).Where(j => j != obj && tabla[j * 8 + 6] == idx).ToList();
            LogReaccion($"Prueba de reacciones: #{obj} {Objetos.NombreDe((int)obj)} → reacción {reac}. Antes: {Bytes(original, o)}; " +
                $"ahora: {Bytes(nuevo, o + 2)}" +
                (comparten.Count > 0 ? $". Comparte registro con: {string.Join(", ", comparten.Select(j => $"#{j} {Objetos.NombreDe(j)}"))}" : "") + ".",
                Color.Orange);
            *(uint*)(efectos + idx * 4) = (uint)(nuevo - efectos);

            if (n < Lugares) inv[n] = obj;
            n++;
        }

        if (_game?.Monster is { } m)
        {
            m.Fatigue = 0;
            m.Stress = 0;
            if (m.Lifespan < VidaPrueba) m.Lifespan = VidaPrueba;
        }

        LogReaccion("Prueba de reacciones: inventario: " +
            string.Join(", ", elegidos.Select(e => $"#{e.Objeto} {Objetos.NombreDe((int)e.Objeto)} (reacción {e.Reaccion})")) +
            ". Dar uno por semana y anotar qué animación hace.", Color.Orange);
    }

    // ------------------------------------------------------------------
    // Registro de la reacción al dar un objeto (con la opción activada, en cualquier ranura).
    // Anota la reacción que tiene el objeto en la tabla y una foto de la estructura que recibe la función del
    // objeto (p1); después compara esa estructura a los 0,3 s, 1,5 s y 4 s para encontrar dónde guarda el juego la
    // animación que eligió (se marcan los valores de 25 a 31).
    // ------------------------------------------------------------------

    private const int FotoBytes = 0x200;
    private string? _archivoReaccion;

    // Además de la consola, en un archivo de la carpeta de configuración del mod (Reloaded-II\User\Mods\...).
    private void LogReaccion(string msg, Color color)
    {
        Log(msg, color);
        try
        {
            _archivoReaccion ??= Path.Combine(Path.GetDirectoryName(_dataDir)!, $"prueba-reacciones-{DateTime.Now:yyyyMMdd-HHmmss}.log");
            File.AppendAllText(_archivoReaccion, $"{DateTime.Now:HH:mm:ss.fff} {msg}{Environment.NewLine}");
        }
        catch
        {
            // sin archivo: queda la consola
        }
    }
    private static readonly int[] MomentosFoto = [300, 1500, 4000];
    private byte[]? _foto;
    private int _fotoDir, _fotoPaso;
    private readonly System.Diagnostics.Stopwatch _fotoReloj = new();

    private static int? ReaccionEnTabla(uint obj, out string bytes)
    {
        bytes = "";
        var tabla = TablaObjetos;
        if (tabla == null || obj >= Vacio) return null;
        var efectos = tabla + DeTablaAEfectos;
        var reg = efectos + *(uint*)(efectos + tabla[obj * 8 + 6] * 4);
        int? reac = null;
        var k = 0;
        for (; k < 10 * 8 && *(ushort*)(reg + k) != 0xFFFF; k += 8)
            if (*(ushort*)(reg + k) == 5) reac = *(ushort*)(reg + k + 4);
        bytes = Bytes(reg, k + 2);
        return reac;
    }

    private static string NombreReaccion(int? r) => r switch
    {
        null => "ninguna",
        25 => "25 se pone contento",
        27 => "27 se arrepiente",
        28 => "28 se enoja",
        29 => "29 se decepciona",
        31 => "31 se deprime",
        _ => $"{r} (sin nombre conocido)"
    };

    private void RegistrarObjetoDado(int p1, byte obj)
    {
        if (!_config.PruebaReacciones) return;
        try
        {
            var reac = ReaccionEnTabla(obj, out var bytes);
            LogReaccion($"[reacción] Objeto dado #{obj} {Objetos.NombreDe(obj)}: reacción en la tabla: {NombreReaccion(reac)}. " +
                $"Registro: {bytes}.", Color.Orange);
            _foto = new byte[FotoBytes];
            Marshal.Copy((nint)p1, _foto, 0, FotoBytes);
            _fotoDir = p1;
            _fotoPaso = 0;
            _fotoReloj.Restart();
            var marcas = Marcas(_foto);
            LogReaccion($"[reacción] p1 = 0x{p1:X8}. Valores de 25 a 31 en p1 al darlo: {(marcas.Length > 0 ? marcas : "ninguno")}.", Color.Orange);
        }
        catch (Exception e)
        {
            LogReaccion($"[reacción] Error al registrar: {e.Message}", Color.Red);
        }
    }

    // Lugares (de 2 bytes) con un valor de 25 a 31, como "+0x4C=27".
    private static string Marcas(byte[] b) => string.Join(", ",
        Enumerable.Range(0, b.Length / 2).Select(i => (i * 2, (int)BitConverter.ToUInt16(b, i * 2)))
            .Where(x => x.Item2 is >= 25 and <= 31).Select(x => $"+0x{x.Item1:X}={x.Item2}"));

    private void SeguirFotoReaccion()
    {
        if (_foto == null || !_fotoReloj.IsRunning || _fotoPaso >= MomentosFoto.Length) return;
        if (_fotoReloj.ElapsedMilliseconds < MomentosFoto[_fotoPaso]) return;
        try
        {
            var ahora = new byte[FotoBytes];
            Marshal.Copy((nint)_fotoDir, ahora, 0, FotoBytes);
            var cambios = new List<string>();
            for (var i = 0; i < FotoBytes; i += 2)
            {
                int a = BitConverter.ToUInt16(_foto, i), b = BitConverter.ToUInt16(ahora, i);
                if (a != b) cambios.Add($"+0x{i:X}: {a}→{b}{(b is >= 25 and <= 31 ? " ◀" : "")}");
            }

            LogReaccion($"[reacción] p1 a los {MomentosFoto[_fotoPaso]} ms: {(cambios.Count > 0 ? string.Join(", ", cambios.Take(60)) : "sin cambios")}" +
                (cambios.Count > 60 ? $" (y {cambios.Count - 60} más)" : "") + ".", Color.Orange);
            _foto = ahora;
        }
        catch (Exception e)
        {
            LogReaccion($"[reacción] Error al comparar: {e.Message}", Color.Red);
        }

        if (++_fotoPaso >= MomentosFoto.Length) _fotoReloj.Reset();
    }
}
