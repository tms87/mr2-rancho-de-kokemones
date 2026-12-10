using System.Drawing;
using System.Runtime.InteropServices;

namespace MRDX.Custom.ItemTolerance;

/// <summary>
///     Gesto del monstruo según el gusto (tabla de consumibles): si le gusta el objeto, se pone contento (gesto 25);
///     si no le gusta, se decepciona (29).
///     El registro de efectos de cada objeto (item_dat.bin) es un pequeño programa que recorre 0x4BDF90, con
///     instrucciones de largo distinto (9/12, leído en el exe):
///       2710 x (4 bytes): salto según x (0: por estación u otra condición → registro índice+1; 1: si es cierta
///         raza → índice-1; 2: al azar → índice+0..2; los índices son relativos al del objeto en la tabla),
///       0, 2, 3 (4 bytes), 1 (8 bytes: [1, sub, parámetro, valor], efecto), 4 (8 bytes),
///       5 g (4 bytes: gesto g en 0x74086C; si no hay, queda 42), FFFF fin.
///     Al dar o pedir el objeto (antes de que el juego recorra el registro), el objeto pasa a apuntar a un registro
///     propio: [5, gesto] y después su registro de siempre sin sus instrucciones 5. Unos segundos después se vuelve a
///     apuntar al original.
///     (9/12: tomar la entrada como de 8 bytes colgaba el juego: desalineaba el programa.)
///     (10/12: tener los registros cambiados todo el tiempo y revisarlos cada segundo cerraba el juego al entrar a un
///     torneo: el juego cambia la tabla de objetos y leerla en ese momento falla. Ahora solo se toca la tabla al
///     dar un objeto, y se comprueba que la memoria se pueda leer y escribir.)
/// </summary>
public unsafe partial class Mod
{
    private const ushort ReaccionLeGusta = 25, ReaccionNoLeGusta = 29;
    private const int RegistroGustoBytes = 12 * 8;
    private const int GestoMs = 3000;

    private static byte* _registroGusto;
    private byte* _gustoTabla;
    private uint* _gustoLugar;
    private uint _gustoOriginal, _gustoNuevo;
    private int _gustoObjeto = -1;
    private readonly System.Diagnostics.Stopwatch _gustoReloj = new();

    [DllImport("kernel32.dll")]
    private static extern nint VirtualQuery(nint direccion, out MemoriaInfo info, nint largo);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoriaInfo
    {
        public nint BaseAddress, AllocationBase;
        public uint AllocationProtect;
        public nint RegionSize;
        public uint State, Protect, Type;
    }

    /// <summary>¿Se puede leer y escribir [p, p+largo)? (MEM_COMMIT y página de lectura/escritura).</summary>
    private static bool MemoriaUsable(void* p, int largo)
    {
        if (p == null) return false;
        var desde = (nint)p;
        var hasta = desde + largo;
        while (desde < hasta)
        {
            if (VirtualQuery(desde, out var mi, Marshal.SizeOf<MemoriaInfo>()) == 0) return false;
            if (mi.State != 0x1000 || (mi.Protect & 0x100) != 0 || (mi.Protect & (0x04 | 0x08 | 0x40 | 0x80)) == 0) return false;
            desde = mi.BaseAddress + mi.RegionSize;
        }

        return true;
    }

    /// <summary>En cada cuadro: pasado el gesto, el objeto vuelve a su registro.</summary>
    private void SeguirReaccionGusto()
    {
        if (_gustoReloj.IsRunning && _gustoReloj.ElapsedMilliseconds > GestoMs) RestaurarGusto();
    }

    private void RestaurarGusto()
    {
        _gustoReloj.Reset();
        var lugar = _gustoLugar;
        _gustoLugar = null;
        _gustoObjeto = -1;
        if (lugar == null) return;
        // Solo si la tabla sigue siendo la misma y el lugar sigue con lo nuestro (si no, el juego ya la cambió).
        if (TablaObjetosSegura() == _gustoTabla && MemoriaUsable(lugar, 4) && *lugar == _gustoNuevo) *lugar = _gustoOriginal;
    }

    private static byte* TablaObjetosSegura()
    {
        var p = (byte**)(_base + (nint)(TablaObjetosVa - StaticBase));
        return MemoriaUsable(p, 4) ? *p : null;
    }

    /// <summary>Largo de la instrucción en p del registro de efectos (0 = fin, -1 = desconocida).</summary>
    private static int LargoInstruccion(byte* p) => *(ushort*)p switch
    {
        0xFFFF => 0,
        0x2710 or 0 or 2 or 3 or 5 => 4,
        1 or 4 => 8,
        _ => -1
    };

    /// <summary>
    ///     Al dar o pedir un objeto (aviso de objeto dado o gancho de efectos, lo que llegue primero): si al monstruo le
    ///     gusta o no le gusta, el objeto apunta a un registro con ese gesto.
    /// </summary>
    private void ReaccionAlDar(int itemId)
    {
        try
        {
            if (_gustoObjeto == itemId && _gustoReloj.IsRunning) return; // ya puesto (llegan los dos avisos)
            RestaurarGusto();
            if (itemId >= Vacio || Consumibles.De(itemId) is not { } c || _game?.Monster is not { } m) return;
            var gusto = GustoConsumible(m, c, out var porque);
            if (gusto is not (1 or 2)) return;
            var reac = gusto == 1 ? ReaccionLeGusta : ReaccionNoLeGusta;

            var tabla = TablaObjetosSegura();
            if (!MemoriaUsable(tabla, DeTablaAEfectos + 4)) return;
            var efectos = tabla + DeTablaAEfectos;
            int idx = tabla[itemId * 8 + 6];
            var lugar = (uint*)(efectos + idx * 4);
            if (!MemoriaUsable(lugar, 4)) return;
            var original = efectos + *lugar;
            if (!MemoriaUsable(original, RegistroGustoBytes)) return;

            if (_registroGusto == null) _registroGusto = (byte*)NativeMemory.AllocZeroed(RegistroGustoBytes);
            var nuevo = _registroGusto;
            *(ushort*)nuevo = 5;
            *(ushort*)(nuevo + 2) = reac;
            var o = 4;
            var k = 0;
            while (true)
            {
                var largo = LargoInstruccion(original + k);
                if (largo == 0) break;
                if (largo < 0 || o + largo + 2 > RegistroGustoBytes || k + largo + 2 > RegistroGustoBytes)
                {
                    Log($"Gesto por gusto: #{itemId} {Objetos.NombreDe(itemId)}: registro no reconocido ({Bytes(original, Math.Min(k + 8, 48))}); queda el gesto del juego.", Color.Orange);
                    return;
                }

                if (*(ushort*)(original + k) != 5) // el gesto que tenía se reemplaza
                {
                    Buffer.MemoryCopy(original + k, nuevo + o, largo, largo);
                    o += largo;
                }

                k += largo;
            }

            *(ushort*)(nuevo + o) = 0xFFFF;

            _gustoTabla = tabla;
            _gustoLugar = lugar;
            _gustoOriginal = *lugar;
            _gustoNuevo = (uint)(nuevo - efectos);
            *lugar = _gustoNuevo;
            _gustoObjeto = itemId;
            _gustoReloj.Restart();
            Log($"Gesto por gusto: #{itemId} {Objetos.NombreDe(itemId)} ({porque}) → " +
                $"{(gusto == 1 ? "se pone contento" : "se decepciona")}. Registro: {Bytes(nuevo, o + 2)}.", Color.LightGreen);
        }
        catch (Exception e)
        {
            Log($"Gesto por gusto: error {e.Message}", Color.Red);
        }
    }
}
