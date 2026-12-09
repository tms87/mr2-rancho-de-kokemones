namespace EditorKokemon.Torneo;

/// <summary>Una fila de la tabla de una etapa por puntos.</summary>
public sealed record FilaTabla(string Id, int Jugados, int Ganados, int Empatados, int Perdidos, int Kos, int DifVida, int Puntos, int KosRecibidos = 0);

/// <summary>
///     La ejecución de una instancia: el sorteo de cada etapa, la carga de resultados, las tablas y los campeones.
///     Todo queda anotado en la instancia (EtapaJugada), así el editor y la Kokedex muestran lo mismo.
/// </summary>
public static class Motor
{
    /// <summary>Qué tiene de malo un formato, o null si se puede jugar.</summary>
    public static string? ValidarFormato(IReadOnlyList<Etapa> etapas)
    {
        if (etapas.Count is < 1 or > 2) return T("El formato tiene que tener una o dos etapas.", "The format must have one or two stages.");
        for (var i = 0; i < etapas.Count; i++)
        {
            var e = etapas[i];
            var ultima = i == etapas.Count - 1;
            if (!Etapa.Tipos.Contains(e.Tipo)) return T($"Etapa {i + 1}: tipo desconocido.", $"Stage {i + 1}: unknown type.");
            if (e.Tipo == "preliminar" && (ultima || etapas[i + 1].Tipo == "preliminar"))
                return T("Los combates preliminares van seguidos de otra etapa (eliminatoria, liga…).", "Preliminary fights must be followed by another stage (knockout, league…).");
            if (e.Tipo == "preliminar" && e.Cuadro is < 2 or > 32)
                return T("Las plazas de los preliminares van de 2 a 32.", "The preliminaries' places go from 2 to 32.");
            if (e.Tipo == "preliminar" && (e.PlazasPreliminar < 1 || e.PlazasPreliminar > e.Cuadro))
                return T($"Las plazas que se juegan en preliminares van de 1 a {e.Cuadro}.", $"The places played in preliminaries go from 1 to {e.Cuadro}.");
            if (e.Tipo == "preliminar" && etapas[i + 1].Tipo == "grupos" && e.Cuadro < 2 * etapas[i + 1].Grupos)
                return T($"Para {etapas[i + 1].Grupos} grupos los preliminares tienen que dar al menos {2 * etapas[i + 1].Grupos} plazas.",
                    $"{etapas[i + 1].Grupos} groups need at least {2 * etapas[i + 1].Grupos} places from the preliminaries.");
            if (e.Tipo == "eliminatoria" && !ultima) return T("La eliminatoria tiene que ser la última etapa.", "The knockout must be the last stage.");
            if (e.Tipo == "grupos" && ultima) return T("Después de los grupos tiene que haber otra etapa (por ejemplo, una eliminatoria entre los campeones).", "Groups must be followed by another stage (for example, a knockout between the winners).");
            if (e.Tipo == "grupos" && e.Grupos < 2) return T("Los grupos tienen que ser 2 o más.", "There must be 2 or more groups.");
            if (!ultima && e.Tipo is "liga" or "suizo" or "grupos" && e.Clasifican < 1) return T($"Etapa {i + 1}: tiene que pasar al menos uno.", $"Stage {i + 1}: at least one must go through.");
            if (e.Vueltas is < 1 or > 2) return T($"Etapa {i + 1}: una o dos vueltas.", $"Stage {i + 1}: one or two rounds.");
            if (e.Orden.Incompleto() is { } falta) return T($"Etapa {i + 1}: {falta}.", $"Stage {i + 1}: {falta}.");
        }

        return null;
    }

    // =====================================================================================
    // Inicio y avance
    // =====================================================================================

    /// <summary>Cierra la inscripción y sortea la primera etapa. Devuelve el error, o null.</summary>
    public static string? Iniciar(Competencia c, Instancia inst, Random rng, Func<string, Ficha?> fichaDe)
    {
        if (inst.Estado != "inscripcion") return T("La instancia ya empezó.", "The instance has already started.");
        if (inst.Participantes.Count < 2) return T("Hacen falta al menos 2 participantes.", "At least 2 participants are needed.");
        if (ValidarFormato(c.Etapas) is { } error) return error;
        var ids = inst.Participantes.Select(p => p.Boveda).ToList();
        if (MaximoParaEtapa(c.Etapas[0], ids.Count) is { } e2) return e2;
        inst.Etapas.Clear();
        inst.Campeon = inst.Subcampeon = null;
        inst.Etapas.Add(IniciarEtapa(c.Etapas[0], ids, inst, rng, fichaDe));
        inst.Estado = "enCurso";
        Avanzar(c, inst, rng, fichaDe);
        return null;
    }

    /// <summary>Vuelve la instancia a la inscripción (borra el sorteo y los resultados).</summary>
    public static void Reiniciar(Competencia c, Instancia inst)
    {
        inst.Etapas.Clear();
        inst.Campeon = inst.Subcampeon = null;
        inst.Estado = "inscripcion";
        c.Campeones.RemoveAll(k => k.Anio == inst.Anio);
    }

    private static string? MaximoParaEtapa(Etapa e, int n)
    {
        if (e.Tipo == "grupos" && n < e.Grupos * 2)
            return T($"Para {e.Grupos} grupos hacen falta al menos {e.Grupos * 2} participantes.", $"{e.Grupos} groups need at least {e.Grupos * 2} participants.");
        return null;
    }

    private static EtapaJugada IniciarEtapa(Etapa cfg, List<string> ids, Instancia inst, Random rng, Func<string, Ficha?> fichaDe)
    {
        var orden = Ordenar(cfg.Orden, ids, inst, rng, fichaDe);
        var ej = new EtapaJugada();
        switch (cfg.Tipo)
        {
            case "liga":
                ej.Grupos.Add([.. orden]);
                ej.Rondas = TodosContraTodos(orden, 0, cfg.Vueltas);
                break;
            case "grupos":
            {
                var grupos = cfg.Orden.Tipo == "entrenador"
                    ? GruposPorEntrenador(orden, cfg.Grupos, id => EntrenadorDe(id, inst, fichaDe))
                    : GruposSerpiente(orden, cfg.Grupos);
                ej.Grupos = grupos;
                var porGrupo = grupos.Select((g, k) => TodosContraTodos(g.Select(x => x!).ToList(), k, cfg.Vueltas)).ToList();
                // Las jornadas de todos los grupos juntas: la jornada 1 de cada grupo es la ronda 1.
                for (var r = 0; r < porGrupo.Max(x => x.Count); r++)
                    ej.Rondas.Add([.. porGrupo.Where(x => r < x.Count).SelectMany(x => x[r])]);
                break;
            }
            case "suizo":
                ej.Grupos.Add([.. orden]);
                ej.Rondas.Add(EmparejarSuizo(cfg, ej, orden, rng));
                break;
            case "eliminatoria":
                ej.Grupos.Add(cfg.Orden.Tipo == "entrenador" ? SepararEntrenadores(Cuadro(orden), id => EntrenadorDe(id, inst, fichaDe)) : Cuadro(orden));
                ej.Rondas.Add(PrimeraRonda(ej.Grupos[0]));
                break;
            case "preliminar":
            {
                if (orden.Count <= cfg.Cuadro) { ej.Directos = [.. orden]; ej.Grupos.Add([]); break; }
                var directos = cfg.Cuadro - Math.Clamp(cfg.PlazasPreliminar, 1, cfg.Cuadro);
                if (cfg.Orden.Tipo == "criterio" && directos > 0)
                {
                    // Empate en el corte: el último que entraría directo y los que tienen su mismo valor van a los
                    // preliminares junto con el primero que los jugaría.
                    var corte = ValorOrden(cfg.Orden, orden[directos], fichaDe);
                    while (directos > 0 && ValorOrden(cfg.Orden, orden[directos - 1], fichaDe) == corte) directos--;
                }

                ej.Directos = orden.Take(directos).ToList();
                var juegan = orden.Skip(directos).ToList();
                ej.Grupos.Add([.. juegan]);
                ej.Rondas = TodosContraTodos(juegan, 0, cfg.Vueltas);
                break;
            }
        }

        return ej;
    }

    /// <summary>
    ///     Después de cargar un resultado: arma la ronda siguiente de la etapa en curso (eliminatoria, suizo). La etapa
    ///     no se cierra sola (salvo que no tenga ningún combate): eso es <see cref="CerrarEtapa"/>.
    /// </summary>
    public static void Avanzar(Competencia c, Instancia inst, Random rng, Func<string, Ficha?> fichaDe)
    {
        while (inst.Estado == "enCurso" && inst.Etapas.Count > 0)
        {
            var i = inst.Etapas.Count - 1;
            var cfg = c.Etapas[i];
            var ej = inst.Etapas[i];
            if (ej.Terminada || !ej.Rondas.All(r => r.All(x => x.Jugado))) return;
            if (EtapaCompleta(cfg, ej))
            {
                // Una etapa sin ningún combate de verdad (por ejemplo, preliminares donde nadie juega) no tiene nada que
                // revisar: se cierra sola.
                if (ej.Rondas.SelectMany(r => r).All(x => x.Vacio)) CerrarEtapa(c, inst, rng, fichaDe);
                return;
            }


            ej.Rondas.Add(cfg.Tipo == "eliminatoria"
                ? SiguienteRonda(ej.Rondas.Last())
                : EmparejarSuizo(cfg, ej, Tabla(cfg, ej, 0).Select(f => f.Id).ToList(), rng));
        }
    }

    /// <summary>Si la etapa ya jugó todo lo que tenía que jugar (y se puede cerrar).</summary>
    public static bool EtapaCompleta(Etapa cfg, EtapaJugada ej) =>
        ej.Rondas.All(r => r.All(x => x.Jugado)) && cfg.Tipo switch
        {
            "eliminatoria" => ej.Rondas.Last().Count <= 1,
            "suizo" => ej.Rondas.Count >= RondasSuizo(cfg, ej.Grupos[0].Count),
            _ => true
        };

    /// <summary>
    ///     Cierra la etapa en curso (acción de quien organiza): fija quiénes pasaron y sortea la etapa siguiente, o
    ///     termina la instancia con su campeón y subcampeón. Una etapa cerrada ya no se edita. Devuelve el error, o null.
    /// </summary>
    public static string? CerrarEtapa(Competencia c, Instancia inst, Random rng, Func<string, Ficha?> fichaDe)
    {
        if (inst.Estado != "enCurso" || inst.Etapas.Count == 0) return T("No hay una etapa en curso.", "There is no stage in progress.");
        var i = inst.Etapas.Count - 1;
        var cfg = c.Etapas[i];
        var ej = inst.Etapas[i];
        if (ej.Terminada) return T("La etapa ya está cerrada.", "The stage is already closed.");
        if (!EtapaCompleta(cfg, ej)) return T("Faltan combates por jugar en esta etapa.", "There are fights left to play in this stage.");

        ej.Terminada = true;
        var ultima = i == c.Etapas.Count - 1;
        ej.Clasificados = Clasificados(cfg, ej, ultima);
        if (!ultima)
        {
            inst.Etapas.Add(IniciarEtapa(c.Etapas[i + 1], ej.Clasificados, inst, rng, fichaDe));
            Avanzar(c, inst, rng, fichaDe);
            return null;
        }

        inst.Campeon = ej.Clasificados.ElementAtOrDefault(0);
        inst.Subcampeon = ej.Clasificados.ElementAtOrDefault(1);
        inst.Estado = "terminada";
        c.Campeones.RemoveAll(k => k.Anio == inst.Anio);
        if (inst.Participante(inst.Campeon) is { } campeon)
        {
            var sub = inst.Participante(inst.Subcampeon);
            c.Campeones.Add(new Campeon
            {
                Anio = inst.Anio, Boveda = campeon.Boveda, Nombre = campeon.Nombre, Entrenador = campeon.Entrenador,
                Subcampeon = sub == null ? null : new Inscripto { Boveda = sub.Boveda, Nombre = sub.Nombre, Entrenador = sub.Entrenador }
            });
            c.Campeones.Sort((a, b) => b.Anio.CompareTo(a.Anio));
        }

        return null;
    }

    /// <summary>
    ///     Carga un resultado a partir de los % de vida finales: gana el que termina con más vida, es KO si el que pierde
    ///     termina en 0 %, y con la misma vida es empate (solo en etapas por puntos). Devuelve el error, o null.
    /// </summary>
    public static string? ResultadoPorVida(Competencia c, Instancia inst, int etapa, int ronda, int combate, int vidaA, int vidaB,
        Random rng, Func<string, Ficha?> fichaDe, bool deshacer = false)
    {
        if (vidaA is < 0 or > 100 || vidaB is < 0 or > 100) return T("La vida final va de 0 a 100 %.", "Final life goes from 0 to 100%.");
        var (ganador, ko) = DeVida(vidaA, vidaB);
        if (ganador == "empate" && etapa >= 0 && etapa < c.Etapas.Count && !c.Etapas[etapa].PorPuntos)
            return T("Misma vida: en una eliminatoria no hay empates. Revisá los porcentajes.", "Same life: there are no draws in a knockout. Check the percentages.");
        return Resultado(c, inst, etapa, ronda, combate, ganador, ko, vidaA, vidaB, rng, fichaDe, deshacer);
    }

    /// <summary>Ganador ("a", "b" o "empate") y KO a partir de los % de vida finales.</summary>
    public static (string Ganador, bool Ko) DeVida(int vidaA, int vidaB)
    {
        var ganador = vidaA > vidaB ? "a" : vidaB > vidaA ? "b" : "empate";
        return (ganador, ganador != "empate" && Math.Min(vidaA, vidaB) == 0);
    }

    /// <summary>
    ///     Carga (o borra, con ganador null) el resultado de un combate de una etapa abierta. Si el cambio altera las
    ///     rondas siguientes de la etapa (eliminatoria: quién pasó; suizo: la tabla con que se emparejó), se descartan y se
    ///     vuelven a armar; sin <paramref name="deshacer"/> devuelve el error, y <see cref="QueSeDescarta"/> dice qué se
    ///     perdería. Una etapa cerrada no se edita. Devuelve el error, o null.
    /// </summary>
    public static string? Resultado(Competencia c, Instancia inst, int etapa, int ronda, int combate, string? ganador, bool ko, int? vidaA, int? vidaB,
        Random rng, Func<string, Ficha?> fichaDe, bool deshacer = false)
    {
        if (Validar(c, inst, etapa, ronda, combate, ganador, ko, vidaA, vidaB) is { } error) return error;
        var ej = inst.Etapas[etapa];
        if (Impacto(c, inst, etapa, ronda, combate, ganador, ko, vidaA, vidaB))
        {
            if (!deshacer) return T("Ese resultado ya armó las rondas siguientes: corregirlo las descarta.", "That result already built the following rounds: fixing it discards them.");
            ej.Rondas.RemoveRange(ronda + 1, ej.Rondas.Count - ronda - 1);
        }

        var x = ej.Rondas[ronda][combate];
        x.Ganador = ganador;
        x.Ko = ganador != null && ganador != "empate" && ko;
        x.VidaA = ganador == null ? null : vidaA;
        x.VidaB = ganador == null ? null : vidaB;
        Avanzar(c, inst, rng, fichaDe);
        return null;
    }

    /// <summary>Qué se descartaría al cargar (o borrar) ese resultado: null si nada, o el texto para pedir confirmación.</summary>
    public static string? QueSeDescarta(Competencia c, Instancia inst, int etapa, int ronda, int combate, string? ganador, bool ko, int? vidaA, int? vidaB) =>
        Validar(c, inst, etapa, ronda, combate, ganador, ko, vidaA, vidaB) == null && Impacto(c, inst, etapa, ronda, combate, ganador, ko, vidaA, vidaB)
            ? T($"Esto descarta las rondas siguientes de la etapa ({inst.Etapas[etapa].Rondas.Count - ronda - 1}) con sus resultados; se vuelven a armar.",
                $"This discards the following rounds of the stage ({inst.Etapas[etapa].Rondas.Count - ronda - 1}) with their results; they are rebuilt.")
            : null;

    private static string? Validar(Competencia c, Instancia inst, int etapa, int ronda, int combate, string? ganador, bool ko, int? vidaA, int? vidaB)
    {
        if (inst.Estado == "inscripcion") return T("La instancia todavía no empezó.", "The instance hasn't started yet.");
        if (etapa < 0 || etapa >= inst.Etapas.Count) return T("No existe esa etapa.", "That stage doesn't exist.");
        var ej = inst.Etapas[etapa];
        var cfg = c.Etapas[etapa];
        if (ej.Terminada) return T("Esa etapa está cerrada: ya no se editan sus resultados.", "That stage is closed: its results can no longer be edited.");
        if (ronda < 0 || ronda >= ej.Rondas.Count || combate < 0 || combate >= ej.Rondas[ronda].Count) return T("No existe ese combate.", "That fight doesn't exist.");
        var x = ej.Rondas[ronda][combate];
        if (x.Vacio) return T("En ese combate uno es un vacío: el otro pasa sin pelear.", "One side of that fight is empty: the other goes through without fighting.");
        if (ganador is not (null or "a" or "b" or "empate")) return T("Ganador inválido.", "Invalid winner.");
        if (ganador == "empate" && !cfg.PorPuntos) return T("En una eliminatoria no hay empates: elegí quién pasa.", "There are no draws in a knockout: pick who goes through.");
        if (vidaA is < 0 or > 100 || vidaB is < 0 or > 100) return T("La vida final va de 0 a 100 %.", "Final life goes from 0 to 100%.");
        if (ganador != null && ko && (ganador == "a" ? vidaB : ganador == "b" ? vidaA : null) is > 0)
            return T("Con KO, el perdedor termina con 0 % de vida.", "With a KO, the loser ends with 0% life.");
        return null;
    }

    /// <summary>
    ///     Si el cambio altera las rondas siguientes de la etapa (eliminatoria: quién pasó; suizo: la tabla con
    ///     que se emparejó). Borrar un resultado con rondas siguientes ya armadas siempre altera.
    /// </summary>
    private static bool Impacto(Competencia c, Instancia inst, int etapa, int ronda, int combate, string? ganador, bool ko, int? vidaA, int? vidaB)
    {
        var ej = inst.Etapas[etapa];
        var cfg = c.Etapas[etapa];
        var x = ej.Rondas[ronda][combate];
        var siguienteExiste = ronda < ej.Rondas.Count - 1 && cfg.Tipo is "eliminatoria" or "suizo";
        if (!siguienteExiste) return false;
        if (ganador == null) return true;
        if (cfg.Tipo != "suizo") return x.Ganador != ganador;

        var antes = (x.Ganador, x.Ko, x.VidaA, x.VidaB);
        (x.Ganador, x.Ko, x.VidaA, x.VidaB) = (ganador, ganador != "empate" && ko, vidaA, vidaB);
        try { return !MismaTabla(cfg, ej, ronda, antes, x); }
        finally { (x.Ganador, x.Ko, x.VidaA, x.VidaB) = antes; }
    }

    /// <summary>
    ///     En el suizo, que corregir una ronda vieja no cambie el orden de la tabla con que se emparejó ninguna de las
    ///     rondas siguientes.
    /// </summary>
    private static bool MismaTabla(Etapa cfg, EtapaJugada ej, int ronda, (string? Ganador, bool Ko, int? VidaA, int? VidaB) antes, Combate x)
    {
        List<List<string>> Ordenes() => Enumerable.Range(ronda, ej.Rondas.Count - 1 - ronda)
            .Select(t => Tabla(cfg, new EtapaJugada { Grupos = ej.Grupos, Rondas = ej.Rondas.Take(t + 1).ToList() }, 0).Select(f => f.Id).ToList()).ToList();
        var ahora = Ordenes();
        var nuevo = (x.Ganador, x.Ko, x.VidaA, x.VidaB);
        (x.Ganador, x.Ko, x.VidaA, x.VidaB) = antes;
        var antesTablas = Ordenes();
        (x.Ganador, x.Ko, x.VidaA, x.VidaB) = nuevo;
        return ahora.Zip(antesTablas).All(p => p.First.SequenceEqual(p.Second));
    }

    // =====================================================================================
    // Tablas y clasificados
    // =====================================================================================

    /// <summary>Tabla de un grupo (liga y suizo: el grupo 0), ordenada: puntos, victorias, KO, diferencia de vida, sorteo.</summary>
    public static List<FilaTabla> Tabla(Etapa cfg, EtapaJugada ej, int grupo)
    {
        var ids = ej.Grupos.ElementAtOrDefault(grupo)?.Where(x => x != null).Select(x => x!).ToList() ?? [];
        var filas = ids.ToDictionary(id => id, id => new int[8]); // J G E P KO difVida puntos KOrecibidos
        foreach (var x in ej.Rondas.SelectMany(r => r).Where(x => x.Grupo == grupo))
        {
            if (x.Vacio)
            {
                // Descanso en el suizo: cuenta como victoria.
                if (x.IdGanador is { } solo && filas.TryGetValue(solo, out var s)) { s[1]++; s[6] += cfg.PuntosVictoria; }
                continue;
            }

            if (x.Ganador == null || !filas.TryGetValue(x.A!, out var a) || !filas.TryGetValue(x.B!, out var b)) continue;
            a[0]++;
            b[0]++;
            var dif = (x.VidaA ?? 0) - (x.VidaB ?? 0);
            a[5] += dif;
            b[5] -= dif;
            if (x.Ganador == "empate")
            {
                a[2]++; b[2]++;
                a[6] += cfg.PuntosEmpate; b[6] += cfg.PuntosEmpate;
                continue;
            }

            var (g, p) = x.Ganador == "a" ? (a, b) : (b, a);
            g[1]++; p[3]++;
            if (x.Ko) { g[4]++; p[7]++; }
            g[6] += cfg.PuntosGanador(x.Ko);
            p[6] += cfg.PuntosPerdedor(x.Ko);
        }

        return ids.Select((id, orden) => (Fila: new FilaTabla(id, filas[id][0], filas[id][1], filas[id][2], filas[id][3], filas[id][4], filas[id][5], filas[id][6], filas[id][7]), Orden: orden))
            .OrderByDescending(t => t.Fila.Puntos).ThenByDescending(t => t.Fila.Ganados).ThenByDescending(t => t.Fila.Kos)
            .ThenByDescending(t => t.Fila.DifVida).ThenBy(t => t.Orden)
            .Select(t => t.Fila).ToList();
    }

    /// <summary>Los que pasan (o, en la última etapa, el campeón primero y el subcampeón segundo).</summary>
    private static List<string> Clasificados(Etapa cfg, EtapaJugada ej, bool ultima)
    {
        switch (cfg.Tipo)
        {
            case "eliminatoria":
            {
                var final = ej.Rondas.LastOrDefault()?.FirstOrDefault();
                return new[] { final?.IdGanador, final?.IdPerdedor }.Where(x => x != null).Select(x => x!).ToList();
            }
            case "preliminar":
            {
                // Los directos y, por las plazas que quedan, los primeros de la tabla de los preliminares.
                var directos = ej.Directos ?? [];
                return [.. directos, .. Tabla(cfg, ej, 0).Select(f => f.Id).Take(Math.Max(0, cfg.Cuadro - directos.Count))];
            }
            case "grupos":
            {
                var tablas = Enumerable.Range(0, ej.Grupos.Count).Select(g => Tabla(cfg, ej, g)).ToList();
                // Primero los primeros de cada grupo, después los segundos…
                return Enumerable.Range(0, cfg.Clasifican).SelectMany(k => tablas.Where(t => k < t.Count).Select(t => t[k].Id)).ToList();
            }
            default:
                return Tabla(cfg, ej, 0).Select(f => f.Id).Take(ultima ? 2 : cfg.Clasifican).ToList();
        }
    }

    // =====================================================================================
    // Sorteo
    // =====================================================================================

    public static List<string> Ordenar(Orden o, List<string> ids, Instancia inst, Random rng, Func<string, Ficha?> fichaDe)
    {
        var mezclados = ids.OrderBy(_ => rng.Next()).ToList();
        switch (o.Tipo)
        {
            case "clasificacion":
                return [.. ids];
            case "criterio":
            {
                int Valor(string id) => ValorOrden(o, id, fichaDe);
                // Los empates quedan en el orden del sorteo.
                return o.Descendente ? mezclados.OrderByDescending(Valor).ToList() : mezclados.OrderBy(Valor).ToList();
            }
            case "entrenador":
            {
                var porEntrenador = mezclados.GroupBy(id => EntrenadorDe(id, inst, fichaDe))
                    .Select(g => g.ToList()).ToList();
                var res = new List<string>();
                for (var bombo = 0; bombo < porEntrenador.Max(g => g.Count); bombo++)
                    res.AddRange(porEntrenador.Where(g => bombo < g.Count).Select(g => g[bombo]).OrderBy(_ => rng.Next()));
                return res;
            }
            default:
                return mezclados;
        }
    }

    /// <summary>El valor por el que el orden por criterio ubica a un participante (0 si no está en la bóveda).</summary>
    public static int ValorOrden(Orden o, string id, Func<string, Ficha?> fichaDe) => fichaDe(id) is { } f ? o.Valor(f) : 0;

    /// <summary>Serpiente: 1..G, G..1, así cada grupo recibe uno de cada bombo.</summary>
    private static List<List<string?>> GruposSerpiente(List<string> orden, int cantidad)
    {
        var grupos = Enumerable.Range(0, cantidad).Select(_ => new List<string?>()).ToList();
        for (var i = 0; i < orden.Count; i++)
        {
            var g = i % cantidad;
            grupos[(i / cantidad) % 2 == 0 ? g : cantidad - 1 - g].Add(orden[i]);
        }

        return grupos;
    }

    /// <summary>
    ///     Grupos parejos (como mucho uno de diferencia) con los monstruos de cada entrenador repartidos: busca un reparto
    ///     sin dos del mismo entrenador en un grupo; si no lo hay (un entrenador con más monstruos que grupos), el que
    ///     tenga menos choques. Respeta el orden de los bombos: cada uno va, si puede, al grupo menos lleno.
    /// </summary>
    public static List<List<string?>> GruposPorEntrenador(List<string> orden, int cantidad, Func<string, string> entrenadorDe)
    {
        var n = orden.Count;
        var capacidad = Enumerable.Range(0, cantidad).Select(k => n / cantidad + (k < n % cantidad ? 1 : 0)).ToArray();
        var ent = orden.Select(entrenadorDe).ToArray();
        var asignado = new int[n];
        var tam = new int[cantidad];
        var pasos = 0;

        bool Buscar(int i, int choques)
        {
            if (i == n) return true;
            if (++pasos > 200_000) return false;
            var candidatos = Enumerable.Range(0, cantidad).Where(k => tam[k] < capacidad[k])
                .Select(k => (k, Mismos: Enumerable.Range(0, i).Count(j => asignado[j] == k && ent[j] == ent[i])))
                .OrderBy(x => x.Mismos).ThenBy(x => tam[x.k]).ThenBy(x => x.k);
            foreach (var (k, mismos) in candidatos)
            {
                if (mismos > choques) break;
                asignado[i] = k; tam[k]++;
                if (Buscar(i + 1, choques - mismos)) return true;
                tam[k]--;
            }

            return false;
        }

        // Primero sin choques; si no se puede, con los menos posibles.
        for (var permitidos = 0; permitidos <= n; permitidos++)
        {
            Array.Clear(tam); pasos = 0;
            if (Buscar(0, permitidos)) break;
        }

        var grupos = Enumerable.Range(0, cantidad).Select(_ => new List<string?>()).ToList();
        for (var i = 0; i < n; i++) grupos[asignado[i]].Add(orden[i]);
        return grupos;
    }

    private static string EntrenadorDe(string id, Instancia inst, Func<string, Ficha?> fichaDe) =>
        (inst.Participante(id)?.Entrenador ?? fichaDe(id)?.Entrenador ?? "").Trim().ToLowerInvariant();

    /// <summary>
    ///     Que en la primera ronda no se enfrenten dos del mismo entrenador, si se puede: cambia de lugar al segundo de un
    ///     combate así con el de otro combate donde el cambio no arma otro igual.
    /// </summary>
    public static List<string?> SepararEntrenadores(List<string?> cuadro, Func<string, string> entrenadorDe)
    {
        var c = cuadro.ToList();
        bool Choca(int k) => c[2 * k] != null && c[2 * k + 1] != null && entrenadorDe(c[2 * k]!) == entrenadorDe(c[2 * k + 1]!);
        bool ChocaCon(string? a, string? b) => a != null && b != null && entrenadorDe(a) == entrenadorDe(b);
        for (var k = 0; k < c.Count / 2; k++)
        {
            if (!Choca(k)) continue;
            for (var j = 0; j < c.Count / 2 && Choca(k); j++)
            {
                if (j == k) continue;
                foreach (var pos in new[] { 2 * j + 1, 2 * j })
                {
                    var otro = pos == 2 * j + 1 ? 2 * j : 2 * j + 1;
                    if (c[pos] == null || ChocaCon(c[2 * k], c[pos]) || ChocaCon(c[otro], c[2 * k + 1])) continue;
                    (c[2 * k + 1], c[pos]) = (c[pos], c[2 * k + 1]);
                    break;
                }
            }
        }

        return c;
    }

    /// <summary>
    ///     El cuadro de una eliminatoria: potencia de 2 con vacíos (null). El orden es el de los cabezas de serie (el 1 y
    ///     el 2 en mitades distintas…) y los vacíos les tocan a los primeros, así nunca se enfrentan dos vacíos.
    /// </summary>
    public static List<string?> Cuadro(List<string> orden)
    {
        var tam = 1;
        while (tam < orden.Count) tam *= 2;
        var semillas = new List<int> { 1 };
        while (semillas.Count < tam)
        {
            var n = semillas.Count * 2;
            semillas = semillas.SelectMany(s => new[] { s, n + 1 - s }).ToList();
        }

        return semillas.Select(s => s <= orden.Count ? orden[s - 1] : null).ToList();
    }

    private static List<Combate> PrimeraRonda(List<string?> cuadro) =>
        Enumerable.Range(0, cuadro.Count / 2).Select(k => new Combate { A = cuadro[2 * k], B = cuadro[2 * k + 1] }).ToList();

    private static List<Combate> SiguienteRonda(List<Combate> anterior) =>
        Enumerable.Range(0, anterior.Count / 2).Select(k => new Combate { A = anterior[2 * k].IdGanador, B = anterior[2 * k + 1].IdGanador }).ToList();

    /// <summary>Todos contra todos (método del círculo); con número impar, uno descansa cada jornada.</summary>
    public static List<List<Combate>> TodosContraTodos(List<string> ids, int grupo, int vueltas)
    {
        var lista = ids.Select(x => (string?)x).ToList();
        if (lista.Count % 2 == 1) lista.Add(null);
        var n = lista.Count;
        var rondas = new List<List<Combate>>();
        for (var r = 0; r < n - 1; r++)
        {
            var ronda = new List<Combate>();
            for (var k = 0; k < n / 2; k++)
            {
                var (a, b) = (lista[k], lista[n - 1 - k]);
                if (a == null || b == null) continue;
                ronda.Add(r % 2 == 0 ? new Combate { Grupo = grupo, A = a, B = b } : new Combate { Grupo = grupo, A = b, B = a });
            }

            rondas.Add(ronda);
            // Gira todos menos el primero.
            var ultimo = lista[n - 1];
            lista.RemoveAt(n - 1);
            lista.Insert(1, ultimo);
        }

        if (vueltas == 2)
            rondas.AddRange(rondas.ToList().Select(r => r.Select(x => new Combate { Grupo = grupo, A = x.B, B = x.A }).ToList()));
        return rondas;
    }

    public static int RondasSuizo(Etapa cfg, int participantes)
    {
        if (cfg.Rondas > 0) return Math.Min(cfg.Rondas, Math.Max(1, participantes - 1));
        var r = 0;
        while (1 << r < participantes) r++;
        return Math.Max(1, r);
    }

    /// <summary>
    ///     Una ronda del suizo: en la primera, la mitad de arriba contra la de abajo; después, los de puntos parecidos
    ///     sin repetir rivales (si no se puede, se repite). Con número impar descansa el último que no descansó.
    /// </summary>
    private static List<Combate> EmparejarSuizo(Etapa cfg, EtapaJugada ej, List<string> porTabla, Random rng)
    {
        var jugados = ej.Rondas.SelectMany(r => r).ToList();
        var lista = porTabla.ToList();
        var ronda = new List<Combate>();
        if (lista.Count % 2 == 1)
        {
            var descansaron = jugados.Where(x => x.Vacio).Select(x => x.IdGanador).ToHashSet();
            var descansa = lista.LastOrDefault(id => !descansaron.Contains(id)) ?? lista.Last();
            lista.Remove(descansa);
            ronda.Add(new Combate { A = descansa });
        }

        if (jugados.Count == 0)
        {
            var mitad = lista.Count / 2;
            ronda.InsertRange(0, Enumerable.Range(0, mitad).Select(k => new Combate { A = lista[k], B = lista[k + mitad] }));
            return ronda;
        }

        var vistos = new HashSet<(string, string)>();
        foreach (var x in jugados.Where(x => !x.Vacio)) { vistos.Add((x.A!, x.B!)); vistos.Add((x.B!, x.A!)); }
        var pares = Emparejar(lista, vistos, 0) ?? Emparejar(lista, [], 0)!;
        ronda.InsertRange(0, pares.Select(p => new Combate { A = p.Item1, B = p.Item2 }));
        return ronda;
    }

    private static List<(string, string)>? Emparejar(List<string> libres, HashSet<(string, string)> vistos, int profundidad)
    {
        if (libres.Count == 0) return [];
        if (profundidad > 5000) return null;
        var a = libres[0];
        for (var k = 1; k < libres.Count; k++)
        {
            var b = libres[k];
            if (vistos.Contains((a, b))) continue;
            var resto = libres.Where((_, i) => i != 0 && i != k).ToList();
            var sub = Emparejar(resto, vistos, profundidad + 1);
            if (sub != null) return [(a, b), .. sub];
        }

        return null;
    }
}
