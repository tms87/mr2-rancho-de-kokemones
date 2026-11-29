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
            Log("Prueba de reacciones: no se encontró la tabla de objetos.", Color.Red);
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
            Log($"Prueba de reacciones: Smoked Snake no tiene entrada de reacción ({Bytes(snake, 40)}).", Color.Red);
            return;
        }

        Log($"Prueba de reacciones: entrada de reacción de Smoked Snake: {Bytes(plantilla, 8)}.", Color.Orange);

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
            else Log($"Prueba de reacciones: #{x.Objeto} {Objetos.NombreDe((int)x.Objeto)} comparte registro con otro elegido; no se prueba.", Color.Orange);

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
            Log($"Prueba de reacciones: #{obj} {Objetos.NombreDe((int)obj)} → reacción {reac}. Antes: {Bytes(original, o)}; " +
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

        Log("Prueba de reacciones: inventario: " +
            string.Join(", ", elegidos.Select(e => $"#{e.Objeto} {Objetos.NombreDe((int)e.Objeto)} (reacción {e.Reaccion})")) +
            ". Dar uno por semana y anotar qué animación hace.", Color.Orange);
    }
}
