namespace MRDX.Custom.ItemTolerance;

/// <summary>
///     Historial de semanas del monstruo que lleva el juego: 8 registros de 6 bytes en la ficha del monstruo
///     (puntero en 0x7605F8) desde +0x1DC, uno por semana, en anillo: semana del mes, mes, año (2 bytes), actividad y
///     un byte más. Encontrado el 3/12 comparando la memoria semana a semana con lo que hizo Tomas. Actividad:
///     1-6 drills livianos (Domino, Study, Run, Shoot, Dodge, Endure), 7-10 pesados (Pull, Meditate, Leap, Swim),
///     11 Errantry (una por semana), 12 Rest, 13 torneo, 14 escapado (una por semana, 9/12), 15 hospital (una por semana, 9/12), 16 Expedition. Un drill fallido se anota igual que el drill.
/// </summary>
public unsafe partial class Mod
{
    private const uint FichaMonstruoPtrVa = 0x7605F8;
    private const int HistorialOff = 0x1DC, HistorialRegistros = 8, HistorialTam = 6;

    private byte[]? LeerHistorial()
    {
        try
        {
            var ficha = *(nint*)(_base + (nint)(FichaMonstruoPtrVa - StaticBase));
            if (ficha == 0) return null;
            var b = new byte[HistorialRegistros * HistorialTam];
            for (var i = 0; i < b.Length; i++) b[i] = ((byte*)ficha)[HistorialOff + i];
            return b;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    ///     Las actividades de las últimas <paramref name="semanas" /> semanas según el historial del juego, de la más
    ///     vieja a la más nueva (null si no se puede leer). Siempre los registros más recientes por fecha: no depende de
    ///     que el mod haya visto empezar la semana.
    /// </summary>
    private List<Actividad>? ActividadesDelJuego(int semanas, out string detalle)
    {
        detalle = "sin leer";
        if (LeerHistorial() is not { } h) return null;
        int Fecha(int i) => (h[i * HistorialTam + 2] | h[i * HistorialTam + 3] << 8) * 1000 + h[i * HistorialTam + 1] * 10 + h[i * HistorialTam];
        var ultimos = Enumerable.Range(0, HistorialRegistros).Where(i => h[i * HistorialTam + 4] != 0)
            .OrderByDescending(Fecha).Take(Math.Clamp(semanas, 1, HistorialRegistros)).Reverse().ToList();
        if (ultimos.Count == 0) return null;
        detalle = string.Join(", ", ultimos.Select(i => $"registro {i} [{string.Join(" ", h.AsSpan(i * HistorialTam, HistorialTam).ToArray())}]"));
        return ultimos.Select(i => DeCodigo(h[i * HistorialTam + 4])).ToList();
    }

    /// <summary>
    ///     La actividad del registro más reciente del historial del juego (la semana anterior a la actual), para
    ///     "si… la semana pasada".
    /// </summary>
    private Actividad? UltimaDelHistorial(out string detalle)
    {
        var l = ActividadesDelJuego(1, out _);
        detalle = l == null ? "sin dato" : $"{l[^1]} según el historial del juego";
        return l?[^1];
    }

    private static Actividad DeCodigo(byte id) => id switch
    {
        >= 1 and <= 6 => Actividad.Light,
        >= 7 and <= 10 => Actividad.Heavy,
        11 => Actividad.Errantry,
        12 => Actividad.Rest,
        13 => Actividad.Battle,
        14 => Actividad.Escapado, // visto 9/12: se anota en cada semana que el monstruo está escapado
        15 => Actividad.Hospital, // visto 9/12: una por semana internado (cansancio al tope)
        16 => Actividad.Expedition, // visto 3/12: se anota en cada una de sus 4 semanas
        _ => Actividad.Play // sin confirmar: lo que no es ninguno de los anteriores
    };
}
