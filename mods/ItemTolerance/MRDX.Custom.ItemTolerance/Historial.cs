namespace MRDX.Custom.ItemTolerance;

/// <summary>
///     Historial de semanas del monstruo que lleva el juego: 8 registros de 6 bytes en la ficha del monstruo
///     (puntero en 0x7605F8) desde +0x1DC, uno por semana, en anillo: semana del mes, mes, año (2 bytes), actividad y
///     un byte más. Encontrado el 3/12 comparando la memoria semana a semana con lo que hizo Tomas. Actividad:
///     1-6 drills livianos (Domino, Study, Run, Shoot, Dodge, Endure), 7-10 pesados (Pull, Meditate, Leap, Swim),
///     11 Errantry (una por semana), 12 Rest, 13 torneo, 16 Expedition. Un drill fallido se anota igual que el drill.
/// </summary>
public unsafe partial class Mod
{
    private const uint FichaMonstruoPtrVa = 0x7605F8;
    private const int HistorialOff = 0x1DC, HistorialRegistros = 8, HistorialTam = 6;
    private byte[]? _historialInicio;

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

    /// <summary>La actividad de la semana que se cierra, del historial del juego (null si no se puede saber).</summary>
    private Actividad? ActividadDelJuego(out string detalle)
    {
        detalle = "sin leer";
        if (LeerHistorial() is not { } ahora) return null;

        // El registro nuevo: el que cambió desde el inicio de la semana; si ninguno cambió (se escribió igual), el
        // más reciente por fecha.
        var nuevo = -1;
        if (_historialInicio is { } antes)
            for (var i = 0; i < HistorialRegistros; i++)
                if (!ahora.AsSpan(i * HistorialTam, HistorialTam).SequenceEqual(antes.AsSpan(i * HistorialTam, HistorialTam)))
                    nuevo = i;
        if (nuevo < 0)
            nuevo = Enumerable.Range(0, HistorialRegistros).MaxBy(i =>
                (ahora[i * HistorialTam + 2] | ahora[i * HistorialTam + 3] << 8) * 1000 + ahora[i * HistorialTam + 1] * 10 + ahora[i * HistorialTam]);

        var r = ahora.AsSpan(nuevo * HistorialTam, HistorialTam);
        var id = r[4];
        detalle = $"registro {nuevo} [{string.Join(" ", r.ToArray())}] = {id}{(_historialInicio == null ? " (sin inicio)" : "")}";
        return id switch
        {
            >= 1 and <= 6 => Actividad.Light,
            >= 7 and <= 10 => Actividad.Heavy,
            11 => Actividad.Errantry,
            12 => Actividad.Rest,
            13 => Actividad.Battle,
            16 => Actividad.Expedition, // visto 3/12: se anota en cada una de sus 4 semanas
            _ => Actividad.Play // sin confirmar: lo que no es ninguno de los anteriores
        };
    }
}
