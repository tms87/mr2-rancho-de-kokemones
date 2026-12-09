using System.Drawing;
using System.Runtime.InteropServices;

namespace MRDX.Custom.ItemTolerance;

/// <summary>
///     Gesto del monstruo según el gusto (tabla de consumibles): si le gusta el objeto, se pone contento (reacción 25);
///     si no le gusta, se decepciona (29). El juego toma el gesto de la entrada de tipo 5 del registro de efectos del
///     objeto (item_dat.bin, ver PruebaReaccion.cs). Justo antes de que el juego lea el registro (aviso de objeto
///     dado o gancho de efectos, lo que llegue primero), el objeto pasa a apuntar a un registro propio: la reacción
///     del gusto y después sus efectos de siempre sin su reacción. Unos segundos después se vuelve a apuntar al
///     original. Sin gusto (o si no es consumible de la tabla) no se toca nada.
/// </summary>
public unsafe partial class Mod
{
    private const ushort ReaccionLeGusta = 25, ReaccionNoLeGusta = 29;
    private const int ReaccionGustoMs = 6000;
    private const int RegistroGustoBytes = 12 * 8;

    private static byte* _registroGusto;
    private uint* _gustoLugar; // lugar del índice en la tabla de efectos que se cambió
    private uint _gustoOriginal, _gustoNuevo;
    private int _gustoObjeto = -1;
    private readonly System.Diagnostics.Stopwatch _gustoReloj = new();

    /// <summary>Pone la reacción del gusto en el registro del objeto (una vez por objeto dado).</summary>
    private void ReaccionPorGusto(int itemId)
    {
        try
        {
            if (_gustoObjeto == itemId && _gustoReloj.IsRunning && _gustoReloj.ElapsedMilliseconds < MismoObjetoMs) return;
            RestaurarReaccionGusto();
            if (Consumibles.De(itemId) is not { } c || _game?.Monster is not { } m) return;
            var gusto = GustoConsumible(m, c, out var porque);
            if (gusto is not (1 or 2)) return;
            var reac = gusto == 1 ? ReaccionLeGusta : ReaccionNoLeGusta;

            var tabla = TablaObjetos;
            if (tabla == null || itemId >= Vacio) return;
            var efectos = tabla + DeTablaAEfectos;
            var lugar = (uint*)(efectos + tabla[itemId * 8 + 6] * 4);
            var original = efectos + *lugar;

            // Plantilla de la entrada de reacción: la de Smoked Snake, con el gesto cambiado.
            var snake = efectos + *(uint*)(efectos + tabla[SmokedSnake * 8 + 6] * 4);
            byte* plantilla = null;
            for (var k = 0; k < 10 * 8 && *(ushort*)(snake + k) != 0xFFFF; k += 8)
                if (*(ushort*)(snake + k) == 5) plantilla = snake + k;
            if (plantilla == null)
            {
                Log("Gesto por gusto: no se encontró la entrada de reacción de Smoked Snake; queda el gesto del juego.", Color.Orange);
                return;
            }

            if (_registroGusto == null) _registroGusto = (byte*)NativeMemory.AllocZeroed(RegistroGustoBytes);
            var nuevo = _registroGusto;
            Buffer.MemoryCopy(plantilla, nuevo, 8, 8);
            *(ushort*)(nuevo + 4) = reac;
            var o = 8;
            for (var k = 0; k < 10 * 8 && *(ushort*)(original + k) != 0xFFFF && o + 10 <= RegistroGustoBytes; k += 8)
            {
                if (*(ushort*)(original + k) == 5) continue; // la reacción que tenía se reemplaza
                Buffer.MemoryCopy(original + k, nuevo + o, 8, 8);
                o += 8;
            }

            *(ushort*)(nuevo + o) = 0xFFFF;

            _gustoLugar = lugar;
            _gustoOriginal = *lugar;
            _gustoNuevo = (uint)(nuevo - efectos);
            *lugar = _gustoNuevo;
            _gustoObjeto = itemId;
            _gustoReloj.Restart();
            Log($"Gesto por gusto: #{itemId} {Objetos.NombreDe(itemId)} ({porque}) → " +
                (gusto == 1 ? "se pone contento" : "se decepciona") + $" (reacción {reac}).", Color.LightGreen);
        }
        catch (Exception e)
        {
            Log($"Gesto por gusto: error {e.Message}", Color.Red);
        }
    }

    /// <summary>Vuelve a apuntar el objeto a su registro original (en cada cuadro, pasado el tiempo del gesto).</summary>
    private void SeguirReaccionGusto()
    {
        if (_gustoReloj.IsRunning && _gustoReloj.ElapsedMilliseconds > ReaccionGustoMs) RestaurarReaccionGusto();
    }

    private void RestaurarReaccionGusto()
    {
        _gustoReloj.Reset();
        if (_gustoLugar == null) return;
        try
        {
            // Solo si sigue siendo el nuestro: si el juego recargó la tabla, ya está la original.
            var tabla = TablaObjetos;
            if (tabla != null && *_gustoLugar == _gustoNuevo) *_gustoLugar = _gustoOriginal;
        }
        catch
        {
            // la tabla ya no está: nada que restaurar
        }

        _gustoLugar = null;
        _gustoObjeto = -1;
    }
}
