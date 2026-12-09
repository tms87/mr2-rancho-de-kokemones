using System.Text.RegularExpressions;

namespace EditorKokemon.Torneo;

/// <summary>Lo que hace falta saber de un monstruo de la bóveda para inscribirlo.</summary>
public sealed record Ficha
{
    public required string Id { get; init; }
    public required string Nombre { get; init; }
    /// <summary>La versión que tiene en la bóveda (por ejemplo "Año 1010"), para distinguir dos del mismo monstruo.</summary>
    public string Version { get; init; } = "";
    public string? Entrenador { get; init; }
    public int Principal { get; init; }
    public int Sub { get; init; }
    public string Raza { get; init; } = "";

    /// <summary>Rango alcanzado en el juego (S..E), o "?" si no se sabe.</summary>
    public string Rango { get; init; } = "?";

    public int EdadMeses { get; init; }

    /// <summary>Los 6 stats por clave (Stats.Claves).</summary>
    public required IReadOnlyDictionary<string, int> Stats { get; init; }

    /// <summary>Año del juego del exportado del que salió (de su "origen"), o null si no se sabe.</summary>
    public int? AnioExportado { get; init; }

    public int Total => Stats.Values.Sum();

    public int Valor(string clave) => clave switch
    {
        "total" => Total,
        "edad" => EdadMeses,
        "rango" => Reglas.NivelRango(Rango),
        _ => Stats.GetValueOrDefault(clave)
    };

    /// <summary>Para reconocer al mismo monstruo en exportados de años distintos (en la bóveda tiene otro id).</summary>
    public string Clave => Reglas.ClaveMonstruo(Nombre, Principal, Sub, Entrenador);
}

/// <summary>Validación de la inscripción a una instancia.</summary>
public static class Reglas
{
    public const int MaxParticipantes = 20;

    /// <summary>De mejor a peor, como el juego (el editor los ofrece en este orden).</summary>
    public static readonly string[] Rangos = ["S", "A", "B", "C", "D", "E"];

    /// <summary>E = 0 … S = 5; desconocido = -1.</summary>
    public static int NivelRango(string? r)
    {
        var i = r == null ? -1 : Array.IndexOf(Rangos, r);
        return i < 0 ? -1 : 5 - i;
    }

    public static string TextoEdad(int meses) => T($"{meses / 12}a {meses % 12}m", $"{meses / 12}y {meses % 12}m");

    public static string ClaveMonstruo(string nombre, int principal, int sub, string? entrenador) =>
        $"{nombre.Trim().ToLowerInvariant()}|{principal}|{sub}|{(entrenador ?? "").Trim().ToLowerInvariant()}";

    /// <summary>El año del exportado en el origen de un monstruo de la bóveda ("exportado 1005-03-2 de Gareth (congelador 3)").</summary>
    public static int? AnioDeOrigen(string? origen)
    {
        var m = Regex.Match(origen ?? "", @"exportado\s+(\d{3,5})-\d{1,2}-\d");
        return m.Success ? int.Parse(m.Groups[1].Value) : null;
    }

    public static bool Comparar(int a, string? op, int b) => op switch
    {
        "<" => a < b, "<=" => a <= b, "=" => a == b, ">=" => a >= b, ">" => a > b, "!=" => a != b, _ => false
    };

    /// <summary>
    ///     Si el monstruo puede inscribirse: null, o el motivo por el que queda descalificado (todos los que no cumple).
    ///     tope: edad máxima en meses de una especie en un rango (null = sin límite), para la edad oficial.
    /// </summary>
    public static string? Motivo(Competencia c, Instancia inst, Ficha f, Func<Ficha, string, int?> tope, Func<string, Ficha?> fichaDe)
    {
        var motivos = new List<string>();
        if (c.ExportadoDelAnio)
        {
            if (f.AnioExportado == null)
                motivos.Add(T($"no se sabe de qué año es su exportado (tiene que ser de {inst.Anio})", $"its export year is unknown (it must be from {inst.Anio})"));
            else if (f.AnioExportado != inst.Anio)
                motivos.Add(T($"viene de un exportado de {f.AnioExportado}, no de {inst.Anio}", $"it comes from a {f.AnioExportado} export, not {inst.Anio}"));
        }

        foreach (var r in c.Requisitos)
        {
            if (r.Incompleto() != null) continue; // un requisito a medio armar no descalifica a nadie
            var falla = r.Tipo switch
            {
                "rango" => NivelRango(f.Rango) is var n && n >= 0 && Comparar(n, r.Op, NivelRango(r.Rango))
                    ? null : T($"su rango es {f.Rango} (pide {Minuscula(r.Texto(c))})", $"its rank is {f.Rango} (requires {Minuscula(r.Texto(c))})"),
                "edad" => Comparar(f.EdadMeses, r.Op, r.Meses ?? 0)
                    ? null : T($"tiene {TextoEdad(f.EdadMeses)} (pide {Minuscula(r.Texto(c))})", $"it is {TextoEdad(f.EdadMeses)} (requires {Minuscula(r.Texto(c))})"),
                "edadOficial" => EdadOficial(c, r, f, tope),
                "noCampeon" => NoCampeon(c, inst, f, fichaDe),
                "statMasAlto" => Stats.Claves.All(s => f.Valor(r.Stat!) >= f.Valor(s))
                    ? null : T($"su stat más alto no es {Torneo.Stats.Nombre(r.Stat!)}", $"its highest stat is not {Torneo.Stats.Nombre(r.Stat!)}"),
                "statMasBajo" => Stats.Claves.All(s => f.Valor(r.Stat!) <= f.Valor(s))
                    ? null : T($"su stat más bajo no es {Torneo.Stats.Nombre(r.Stat!)}", $"its lowest stat is not {Torneo.Stats.Nombre(r.Stat!)}"),
                "stat" => Comparar(f.Valor(r.Stat!), r.Op, r.Numero!.Value)
                    ? null : T($"{Torneo.Stats.Nombre(r.Stat!)} {f.Valor(r.Stat!)} (pide {NombreOpCorto(r)})", $"{Torneo.Stats.Nombre(r.Stat!)} {f.Valor(r.Stat!)} (requires {NombreOpCorto(r)})"),
                "difStats" => Math.Abs(f.Valor(r.Stat!) - f.Valor(r.Stat2!)) is var d && Comparar(d, r.Op, r.Numero!.Value)
                    ? null : T($"la diferencia entre {Torneo.Stats.Nombre(r.Stat!)} y {Torneo.Stats.Nombre(r.Stat2!)} es {d} (pide {NombreOpCorto(r)})",
                        $"the difference between {Torneo.Stats.Nombre(r.Stat!)} and {Torneo.Stats.Nombre(r.Stat2!)} is {d} (requires {NombreOpCorto(r)})"),
                "difStatResto" => DifResto(r, f),
                _ => null
            };
            if (falla != null) motivos.Add(falla);
        }

        return motivos.Count == 0 ? null : string.Join("; ", motivos);
    }

    private static string Minuscula(string s) => s.Length > 0 ? char.ToLowerInvariant(s[0]) + s[1..] : s;

    private static string NombreOpCorto(Requisito r) => $"{Requisito.NombreOp(r.Op)} {r.Numero}";

    private static string? EdadOficial(Competencia c, Requisito r, Ficha f, Func<Ficha, string, int?> tope)
    {
        var rango = r.Rango ?? c.Rango ?? (f.Rango != "?" ? f.Rango : null);
        if (rango == null) return null;
        if (tope(f, rango) is not { } t || f.EdadMeses <= t) return null;
        return T($"tiene {TextoEdad(f.EdadMeses)}, más que el tope oficial del rango {rango} para su especie ({TextoEdad(t)})",
            $"it is {TextoEdad(f.EdadMeses)}, over its species' official rank {rango} cap ({TextoEdad(t)})");
    }

    private static string? NoCampeon(Competencia c, Instancia inst, Ficha f, Func<string, Ficha?> fichaDe)
    {
        foreach (var k in c.Campeones.Where(k => k.Anio != inst.Anio))
            if (k.Boveda == f.Id || fichaDe(k.Boveda)?.Clave == f.Clave)
                return T($"ya ganó esta competencia en {k.Anio}", $"it already won this competition in {k.Anio}");
        return null;
    }

    private static string? DifResto(Requisito r, Ficha f)
    {
        var x = f.Valor(r.Stat!);
        var fallan = Stats.Claves.Where(s => s != r.Stat && !Comparar(x - f.Valor(s), r.Op, r.Numero!.Value)).ToList();
        if (fallan.Count == 0) return null;
        return T($"{Torneo.Stats.Nombre(r.Stat!)} menos {string.Join(", ", fallan.Select(s => $"{Torneo.Stats.Nombre(s)} da {x - f.Valor(s)}"))} (pide {NombreOpCorto(r)})",
            $"{Torneo.Stats.Nombre(r.Stat!)} minus {string.Join(", ", fallan.Select(s => $"{Torneo.Stats.Nombre(s)} is {x - f.Valor(s)}"))} (requires {NombreOpCorto(r)})");
    }

    /// <summary>
    ///     Inscribe un monstruo en una instancia: queda como participante o, si no cumple, como descalificado con el
    ///     motivo. Devuelve el aviso para mostrar.
    /// </summary>
    public static (bool Participa, string Aviso) Inscribir(Competencia c, Instancia inst, Ficha f, Func<Ficha, string, int?> tope, Func<string, Ficha?> fichaDe)
    {
        if (inst.Estado != "inscripcion")
            return (false, T("La instancia ya empezó: no se pueden sumar participantes.", "The instance has already started: no more participants."));
        var todos = inst.Participantes.Concat(inst.Descalificados).ToList();
        if (todos.Any(p => p.Boveda == f.Id || fichaDe(p.Boveda)?.Clave == f.Clave))
            return (false, T($"{f.Nombre} ya está inscripto en {c.Nombre} {inst.Anio}.", $"{f.Nombre} is already registered in {c.Nombre} {inst.Anio}."));
        var motivo = Motivo(c, inst, f, tope, fichaDe);
        var ins = new Inscripto { Boveda = f.Id, Nombre = f.Nombre, Entrenador = f.Entrenador, Raza = f.Raza, Motivo = motivo };
        if (motivo != null)
        {
            inst.Descalificados.Add(ins);
            return (false, T($"{f.Nombre} queda descalificado: {motivo}.", $"{f.Nombre} is disqualified: {motivo}."));
        }

        var max = Cupo(c);
        if (inst.Participantes.Count >= max)
            return (false, T($"{c.Nombre} {inst.Anio} ya tiene {max} participantes.", $"{c.Nombre} {inst.Anio} already has {max} participants."));
        inst.Participantes.Add(ins);
        return (true, T($"{f.Nombre} inscripto ({inst.Participantes.Count} de {max}).", $"{f.Nombre} registered ({inst.Participantes.Count} of {max})."));
    }

    /// <summary>Cuántos participantes admite la competencia.</summary>
    public static int Cupo(Competencia c) => c.MaxParticipantes > 0 ? Math.Min(c.MaxParticipantes, MaxParticipantes) : MaxParticipantes;

    /// <summary>
    ///     Otorga una excepción a un descalificado: pasa a participante con el motivo de la excepción (texto libre).
    ///     Respeta el cupo. Devuelve si entró y el aviso para mostrar.
    /// </summary>
    public static (bool Ok, string Aviso) OtorgarExcepcion(Competencia c, Instancia inst, Inscripto p, string? excepcion)
    {
        if (inst.Estado != "inscripcion")
            return (false, T("La instancia ya empezó: no se pueden sumar participantes.", "The instance has already started: no more participants."));
        if (string.IsNullOrWhiteSpace(excepcion))
            return (false, T("Escribí el motivo de la excepción.", "Write the reason for the exception."));
        if (!inst.Descalificados.Contains(p))
            return (false, T("Elegí un descalificado.", "Pick a disqualified one."));
        var max = Cupo(c);
        if (inst.Participantes.Count >= max)
            return (false, T($"{c.Nombre} {inst.Anio} ya tiene {max} participantes.", $"{c.Nombre} {inst.Anio} already has {max} participants."));
        p.Excepcion = excepcion.Trim();
        inst.Descalificados.Remove(p);
        inst.Participantes.Add(p);
        return (true, T($"{p.Nombre} inscripto por excepción ({inst.Participantes.Count} de {max}).", $"{p.Nombre} registered by exception ({inst.Participantes.Count} of {max})."));
    }

    /// <summary>Vuelve a validar a todos (participantes y descalificados) con los requisitos actuales.</summary>
    public static string Revalidar(Competencia c, Instancia inst, Func<Ficha, string, int?> tope, Func<string, Ficha?> fichaDe)
    {
        if (inst.Estado != "inscripcion") return T("La instancia ya empezó: no se revalida.", "The instance has already started: not revalidated.");
        var todos = inst.Participantes.Concat(inst.Descalificados).ToList();
        var antes = inst.Participantes.Count;
        inst.Participantes.Clear();
        inst.Descalificados.Clear();
        foreach (var p in todos)
        {
            var f = fichaDe(p.Boveda);
            if (f == null)
            {
                p.Motivo = T("no está en la bóveda", "not in the vault");
                inst.Descalificados.Add(p);
                continue;
            }

            if (!string.IsNullOrWhiteSpace(p.Excepcion))
            {
                // Con excepción sigue participando (si hay lugar); el motivo se actualiza con lo que no cumple hoy.
                p.Motivo = Motivo(c, inst, f, tope, fichaDe);
                if (inst.Participantes.Count < Cupo(c)) inst.Participantes.Add(p);
                else { p.Motivo = T("no hay más lugar", "no room left"); inst.Descalificados.Add(p); }
                continue;
            }

            var n = inst.Participantes.Count + inst.Descalificados.Count;
            Inscribir(c, inst, f, tope, fichaDe);
            if (inst.Participantes.Count + inst.Descalificados.Count == n)
            {
                // No entró por el cupo: queda como descalificado, para no perderlo.
                p.Motivo = T("no hay más lugar", "no room left");
                inst.Descalificados.Add(p);
            }
        }

        return T($"Revalidados: {inst.Participantes.Count} participantes y {inst.Descalificados.Count} descalificados (antes {antes} participantes).",
            $"Revalidated: {inst.Participantes.Count} participants and {inst.Descalificados.Count} disqualified (before: {antes} participants).");
    }
}
