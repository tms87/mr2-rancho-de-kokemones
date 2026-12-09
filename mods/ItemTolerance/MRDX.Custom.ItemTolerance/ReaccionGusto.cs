using System.Drawing;
using System.Runtime.InteropServices;
using MRDX.Base.Mod.Interfaces;

namespace MRDX.Custom.ItemTolerance;

/// <summary>
///     Gesto del monstruo según el gusto (tabla de consumibles): si le gusta el objeto, se pone contento (reacción 25);
///     si no le gusta, se decepciona (29). El juego toma el gesto de la entrada de tipo 5 del registro de efectos del
///     objeto (item_dat.bin, ver PruebaReaccion.cs).
///     Cambiarlo en el momento de darlo colgó el juego (9/12: la animación se prepara antes, al elegir el objeto). Por
///     eso los registros quedan cambiados mientras esté ese monstruo: cada segundo se mira raza y objetos que le
///     gustan / no le gustan, y si cambió (o el juego volvió a cargar la tabla) se arma todo de nuevo.
///     Cada objeto con gusto recibe un registro propio (la reacción y después sus efectos de siempre sin su reacción).
///     Si comparte registro con otros objetos, se le da un índice de registro que no use ningún objeto, para no
///     cambiarles el gesto a los demás; si no hay libres, cambia el compartido (se avisa en el log).
/// </summary>
public unsafe partial class Mod
{
    private const ushort ReaccionLeGusta = 25, ReaccionNoLeGusta = 29;
    private const int RegistroGustoBytes = 12 * 8;

    private static byte* _registrosGusto; // un registro por objeto (Vacio registros)
    private byte* _gustoTabla;
    private string? _gustoFirma;
    private readonly Dictionary<nint, uint> _gustoOriginales = []; // lugar del índice → offset original
    private readonly Dictionary<int, (nint Lugar, uint Nuevo)> _gustoPorObjeto = [];
    private readonly List<(int Id, byte Original, byte Nuevo)> _gustoIndices = [];
    private readonly System.Diagnostics.Stopwatch _gustoReloj = new();

    /// <summary>En cada cuadro: una vez por segundo, pone o actualiza los gestos del monstruo actual.</summary>
    private void SeguirReaccionGusto()
    {
        if (_gustoReloj.IsRunning && _gustoReloj.ElapsedMilliseconds < 1000) return;
        _gustoReloj.Restart();
        try
        {
            var tabla = TablaObjetos;
            if (tabla == null || _game?.Monster is not { } m) return;
            if (tabla != _gustoTabla)
            {
                // Tabla nueva (o primera vez): lo cambiado en la anterior ya no está.
                _gustoOriginales.Clear();
                _gustoPorObjeto.Clear();
                _gustoIndices.Clear();
                _gustoTabla = tabla;
                _gustoFirma = null;
            }

            var firma = $"{(int)m.GenusMain}/{(int)m.ItemLike}/{(int)m.ItemDislike}";
            var intacto = _gustoOriginales.Keys.All(EsNuestro) && _gustoIndices.All(x => tabla[x.Id * 8 + 6] == x.Nuevo);
            if (firma == _gustoFirma && intacto) return;
            RestaurarGustos(tabla);
            _gustoFirma = firma;
            PonerGustos(tabla, m);
        }
        catch (Exception e)
        {
            Log($"Gesto por gusto: error {e.Message}", Color.Red);
        }
    }

    private void RestaurarGustos(byte* tabla)
    {
        foreach (var (lugar, original) in _gustoOriginales)
            if (EsNuestro(lugar)) *(uint*)lugar = original;
        foreach (var (id, original, nuevo) in _gustoIndices)
            if (tabla[id * 8 + 6] == nuevo) tabla[id * 8 + 6] = original;
        _gustoOriginales.Clear();
        _gustoPorObjeto.Clear();
        _gustoIndices.Clear();
    }

    private bool EsNuestro(nint lugar) => _gustoPorObjeto.Values.Any(x => x.Lugar == lugar && x.Nuevo == *(uint*)lugar);

    /// <summary>
    ///     Al dar o pedir un objeto: si comparte registro con otro objeto con otro gesto, el registro pasa a ser el de
    ///     este (el último armado gana mientras tanto).
    /// </summary>
    private void ReaccionAlDar(int itemId)
    {
        try
        {
            if (!_gustoPorObjeto.TryGetValue(itemId, out var x) || TablaObjetos != _gustoTabla) return;
            if (*(uint*)x.Lugar != x.Nuevo && EsNuestro(x.Lugar))
            {
                *(uint*)x.Lugar = x.Nuevo;
                Log($"Gesto por gusto: #{itemId} {Objetos.NombreDe(itemId)} comparte registro; se pone el suyo al darlo.", Color.LightGreen);
            }
        }
        catch (Exception e)
        {
            Log($"Gesto por gusto: error {e.Message}", Color.Red);
        }
    }

    private void PonerGustos(byte* tabla, IMonster m)
    {
        var efectos = tabla + DeTablaAEfectos;
        byte* Registro(int idx) => efectos + *(uint*)(efectos + idx * 4);

        var elegidos = new List<(Consumible C, ushort Reac)>();
        foreach (var c in Consumibles.Todos)
        {
            if (c.Id >= Vacio) continue;
            var g = GustoConsumible(m, c, out _);
            if (g is 1 or 2) elegidos.Add((c, g == 1 ? ReaccionLeGusta : ReaccionNoLeGusta));
        }

        if (elegidos.Count == 0) return;

        // Entradas de reacción (tipo 5) de todos los objetos: se busca cuál de sus campos es el gesto (el que solo
        // tiene valores de 25 a 31 y más de uno distinto). Como plantilla se usa una entrada real de un objeto que ya
        // hace ese gesto; si no hay, una de otro gesto con el campo cambiado. (9/12: escribir el gesto en +4 colgó el
        // juego; la entrada de Smoked Snake es 05 00 19 00 01 00 01 00.)
        var entradas = new Dictionary<ulong, int>(); // entrada (8 bytes) → un objeto que la tiene
        for (var id = 0; id < Vacio; id++)
        {
            var r = Registro(tabla[id * 8 + 6]);
            for (var k = 0; k < 10 * 8 && *(ushort*)(r + k) != 0xFFFF; k += 8)
                if (*(ushort*)(r + k) == 5) entradas.TryAdd(*(ulong*)(r + k), id);
        }

        static ushort Campo(ulong e, int off) => (ushort)(e >> (off * 8));
        // El tipo 5 también se usa para otras cosas (Crab's Claw: 05 00 32 00 07 00 32 00): las de gesto tienen 1 en +4
        // (9/12: Smoked Snake 1B y 19, Star Prune 19, Irritater 1C y 1F, Griever 1D, con 0 o 1 en +6).
        foreach (var e in entradas.Keys.Where(e => Campo(e, 4) != 1).ToList()) entradas.Remove(e);
        var campo = new[] { 2, 4, 6 }.FirstOrDefault(off =>
            entradas.Keys.All(e => Campo(e, off) is >= 25 and <= 31) && entradas.Keys.Select(e => Campo(e, off)).Distinct().Count() > 1);
        var listaEntradas = string.Join(", ", entradas.Select(x => $"{BitConverter.ToString(BitConverter.GetBytes(x.Key)).Replace("-", " ")} (#{x.Value} {Objetos.NombreDe(x.Value)})"));
        if (campo == 0)
        {
            Log($"Gesto por gusto: no se encontró qué campo es el gesto; quedan los gestos del juego. Entradas: {listaEntradas}.", Color.Orange);
            return;
        }

        ulong Plantilla(ushort reac)
        {
            // Una entrada real con ese gesto, mejor con 0 en +6 (como Star Prune y Griever, que tienen un solo gesto).
            foreach (var e in entradas.Keys.OrderBy(e => Campo(e, 6)))
                if (Campo(e, campo) == reac) return e;
            var b = entradas.Keys.First();
            var mask = 0xFFFFUL << (campo * 8);
            return (b & ~mask) | ((ulong)reac << (campo * 8));
        }

        // Índices de registro: cuántos hay (la tabla de offsets termina donde empieza el primer registro) y cuáles
        // no usa ningún objeto.
        var usados = new int[256];
        for (var id = 0; id < Vacio; id++) usados[tabla[id * 8 + 6]]++;
        var cantidad = (int)Math.Min(256, *(uint*)efectos / 4);
        for (var i = 0; i < cantidad; i++) cantidad = (int)Math.Min(cantidad, *(uint*)(efectos + i * 4) / 4);
        var libres = new Queue<int>(Enumerable.Range(0, cantidad).Where(i => usados[i] == 0));

        if (_registrosGusto == null) _registrosGusto = (byte*)NativeMemory.AllocZeroed((nuint)(Vacio * RegistroGustoBytes));

        var hechos = new List<string>();
        foreach (var (c, reac) in elegidos)
        {
            int idx = tabla[c.Id * 8 + 6];
            var original = Registro(idx);
            var nuevo = _registrosGusto + c.Id * RegistroGustoBytes;
            *(ulong*)nuevo = Plantilla(reac);
            var o = 8;
            for (var k = 0; k < 10 * 8 && *(ushort*)(original + k) != 0xFFFF && o + 10 <= RegistroGustoBytes; k += 8)
            {
                if (*(ushort*)(original + k) == 5) continue; // la reacción que tenía se reemplaza
                Buffer.MemoryCopy(original + k, nuevo + o, 8, 8);
                o += 8;
            }

            *(ushort*)(nuevo + o) = 0xFFFF;

            var nota = "";
            if (usados[idx] > 1)
            {
                if (libres.Count > 0)
                {
                    var libre = libres.Dequeue();
                    _gustoIndices.Add((c.Id, (byte)idx, (byte)libre));
                    tabla[c.Id * 8 + 6] = (byte)libre;
                    idx = libre;
                }
                else
                {
                    var con = Enumerable.Range(0, Vacio).Where(j => j != c.Id && tabla[j * 8 + 6] == idx).Select(j => $"#{j}");
                    nota = $" (comparte registro con {string.Join(" ", con)}: les cambia el gesto también)";
                }
            }

            var lugar = (uint*)(efectos + idx * 4);
            var nuevoOff = (uint)(nuevo - efectos);
            _gustoOriginales.TryAdd((nint)lugar, *lugar);
            _gustoPorObjeto[c.Id] = ((nint)lugar, nuevoOff);
            *lugar = nuevoOff;
            hechos.Add($"#{c.Id} {Objetos.NombreDe(c.Id)} {(reac == ReaccionLeGusta ? "contento" : "decepcionado")}{nota}");
        }

        Log($"Gesto por gusto (raza #{(int)m.GenusMain}): {string.Join(", ", hechos)}. Gesto en el campo +{campo}. Entradas del juego: {listaEntradas}" +
            $"; {libres.Count} índices libres sin usar.", Color.LightGreen);
    }
}
