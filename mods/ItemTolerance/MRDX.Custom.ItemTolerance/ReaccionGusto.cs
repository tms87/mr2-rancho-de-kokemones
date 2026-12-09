using System.Drawing;
using System.Runtime.InteropServices;
using MRDX.Base.Mod.Interfaces;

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
///     Mientras esté el monstruo, cada objeto con gusto apunta a un registro propio: [5, gesto] y después su registro
///     de siempre sin sus instrucciones 5. Cada segundo se mira raza y objetos que le gustan / no le gustan; si
///     cambió (o el juego volvió a cargar la tabla) se arma todo de nuevo. Si el registro lo comparten objetos con
///     gestos distintos, al darlo se pone el del objeto dado (el gesto se lee en ese momento).
///     (9/12: tomar la entrada como de 8 bytes colgaba el juego: desalineaba el programa.)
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
                        _gustoTabla = tabla;
                _gustoFirma = null;
            }

            var firma = $"{(int)m.GenusMain}/{(int)m.ItemLike}/{(int)m.ItemDislike}";
            var intacto = _gustoOriginales.Keys.All(EsNuestro);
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
        _gustoOriginales.Clear();
        _gustoPorObjeto.Clear();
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

    /// <summary>Largo de la instrucción en p del registro de efectos (0 = fin, -1 = desconocida).</summary>
    private static int LargoInstruccion(byte* p) => *(ushort*)p switch
    {
        0xFFFF => 0,
        0x2710 or 0 or 2 or 3 or 5 => 4,
        1 or 4 => 8,
        _ => -1
    };

    private void PonerGustos(byte* tabla, IMonster m)
    {
        var efectos = tabla + DeTablaAEfectos;

        var elegidos = new List<(Consumible C, ushort Reac)>();
        foreach (var c in Consumibles.Todos)
        {
            if (c.Id >= Vacio) continue;
            var g = GustoConsumible(m, c, out _);
            if (g is 1 or 2) elegidos.Add((c, g == 1 ? ReaccionLeGusta : ReaccionNoLeGusta));
        }

        if (elegidos.Count == 0) return;
        if (_registrosGusto == null) _registrosGusto = (byte*)NativeMemory.AllocZeroed((nuint)(Vacio * RegistroGustoBytes));

        var usados = new int[256];
        for (var id = 0; id < Vacio; id++) usados[tabla[id * 8 + 6]]++;

        var hechos = new List<string>();
        foreach (var (c, reac) in elegidos)
        {
            int idx = tabla[c.Id * 8 + 6];
            var lugar = (uint*)(efectos + idx * 4);
            var original = efectos + (_gustoOriginales.TryGetValue((nint)lugar, out var orig) ? orig : *lugar);
            var nuevo = _registrosGusto + c.Id * RegistroGustoBytes;
            *(ushort*)nuevo = 5;
            *(ushort*)(nuevo + 2) = reac;
            var o = 4;
            var k = 0;
            var ok = true;
            while (true)
            {
                var largo = LargoInstruccion(original + k);
                if (largo == 0) break;
                if (largo < 0 || o + largo + 2 > RegistroGustoBytes)
                {
                    ok = false;
                    break;
                }

                if (*(ushort*)(original + k) != 5) // el gesto que tenía se reemplaza
                {
                    Buffer.MemoryCopy(original + k, nuevo + o, largo, largo);
                    o += largo;
                }

                k += largo;
            }

            if (!ok)
            {
                hechos.Add($"#{c.Id} {Objetos.NombreDe(c.Id)} sin cambiar (registro no reconocido: {Bytes(original, Math.Min(k + 8, 48))})");
                continue;
            }

            *(ushort*)(nuevo + o) = 0xFFFF;

            var nota = "";
            if (usados[idx] > 1)
            {
                var con = Enumerable.Range(0, Vacio).Where(j => j != c.Id && tabla[j * 8 + 6] == idx).Select(j => $"#{j}");
                nota = $" (comparte registro con {string.Join(" ", con)})";
            }

            var nuevoOff = (uint)(nuevo - efectos);
            _gustoOriginales.TryAdd((nint)lugar, *lugar);
            _gustoPorObjeto[c.Id] = ((nint)lugar, nuevoOff);
            *lugar = nuevoOff;
            hechos.Add($"#{c.Id} {Objetos.NombreDe(c.Id)} {(reac == ReaccionLeGusta ? "contento" : "decepcionado")}{nota}: {Bytes(nuevo, o + 2)}");
        }

        Log($"Gesto por gusto (raza #{(int)m.GenusMain}): {string.Join("; ", hechos)}.", Color.LightGreen);
    }
}
