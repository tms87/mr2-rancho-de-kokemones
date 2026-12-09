using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EditorKokemon.Torneo;

/// <summary>
///     Una competencia de la liga (competencias\definiciones\&lt;id&gt;.json): su configuración (requisitos, formato,
///     ordenamiento y puntos que otorga) y sus instancias, una por año del juego ("Torneo Oficial Rank E 1005"), cada una
///     con sus participantes, descalificados, combates y campeones. Sin nada de WinForms: lo usan el editor y las pruebas.
/// </summary>
public sealed class Competencia
{
    [JsonPropertyName("formato")] public int Formato { get; set; } = 1;
    [JsonPropertyName("nombre")] public string Nombre { get; set; } = "";
    [JsonPropertyName("descripcion")] public string? Descripcion { get; set; }

    /// <summary>Rango de la competencia (S..E), para mostrarla y para la "edad oficial"; opcional.</summary>
    [JsonPropertyName("rango")] public string? Rango { get; set; }

    [JsonPropertyName("requisitos")] public List<Requisito> Requisitos { get; set; } = [];

    /// <summary>Requisito universal: el participante tiene que venir de un exportado del año de la instancia.</summary>
    [JsonPropertyName("exportadoDelAnio")] public bool ExportadoDelAnio { get; set; } = true;

    [JsonPropertyName("maxParticipantes")] public int MaxParticipantes { get; set; } = Reglas.MaxParticipantes;

    /// <summary>Las etapas de combates: una (liga, eliminatoria, suizo) o dos (grupos y final, preliminares y cuadro).</summary>
    [JsonPropertyName("etapas")] public List<Etapa> Etapas { get; set; } = [];

    [JsonPropertyName("puntos")] public PuntosOtorgados Puntos { get; set; } = new();
    [JsonPropertyName("instancias")] public List<Instancia> Instancias { get; set; } = [];

    /// <summary>Campeones históricos, uno por instancia terminada (se anota al terminar).</summary>
    [JsonPropertyName("campeones")] public List<Campeon> Campeones { get; set; } = [];

    public Instancia? Instancia(int anio) => Instancias.FirstOrDefault(i => i.Anio == anio);

    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static Competencia Leer(string archivo) =>
        JsonSerializer.Deserialize<Competencia>(File.ReadAllText(archivo), Json) ?? throw new InvalidDataException("archivo vacío");

    public void Guardar(string archivo)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(archivo)!);
        File.WriteAllText(archivo, JsonSerializer.Serialize(this, Json).ReplaceLineEndings("\n") + "\n", new UTF8Encoding(false));
    }

    /// <summary>Nombre de archivo (sin extensión) para una competencia nueva: el nombre sin caracteres raros.</summary>
    public static string IdDesdeNombre(string nombre)
    {
        var invalidos = Path.GetInvalidFileNameChars();
        var s = new string(nombre.Where(c => !invalidos.Contains(c)).ToArray()).Trim();
        return s.Length > 0 ? s : "competencia";
    }
}

public sealed class PuntosOtorgados
{
    [JsonPropertyName("campeon")] public int Campeon { get; set; } = 2;
    [JsonPropertyName("subcampeon")] public int Subcampeon { get; set; } = 1;
}

public sealed class Campeon
{
    [JsonPropertyName("anio")] public int Anio { get; set; }
    [JsonPropertyName("boveda")] public string Boveda { get; set; } = "";
    [JsonPropertyName("nombre")] public string Nombre { get; set; } = "";
    [JsonPropertyName("entrenador")] public string? Entrenador { get; set; }
    [JsonPropertyName("subcampeon")] public Inscripto? Subcampeon { get; set; }
}

// =====================================================================================
// Requisitos
// =====================================================================================

public static class Stats
{
    /// <summary>Los 6 stats como los guarda el monstruo (offsets 0x08..0x12 desde el final de la cabecera).</summary>
    public static readonly string[] Claves = ["vida", "poder", "defensa", "habilidad", "velocidad", "inteligencia"];

    public static string Nombre(string clave) => clave switch
    {
        "vida" => T("Vida", "Life"), "poder" => T("Poder", "Power"), "defensa" => T("Defensa", "Defense"),
        "habilidad" => T("Habilidad", "Skill"), "velocidad" => T("Velocidad", "Speed"), "inteligencia" => T("Inteligencia", "Intelligence"),
        "total" => T("Total", "Total"), "edad" => T("Edad", "Age"), "rango" => T("Rango", "Rank"),
        _ => clave
    };
}

/// <summary>
///     Un requisito de inscripción. Cada tipo usa algunos campos:
///       rango       — rango del monstruo (op) Valor (S..E; "mayor" es mejor: S &gt; A &gt; … &gt; E).
///       edad        — edad (op) Meses.
///       edadOficial — edad &lt;= tope de edad de Rango para su especie (Rango vacío: el de la competencia).
///       noCampeon   — no ganó antes esta competencia (el mismo monstruo: nombre, razas y entrenador).
///       statMasAlto / statMasBajo — Stat es el más alto / más bajo de los 6 (los empates valen).
///       stat        — Stat (op) Numero ("total" = la suma de los 6).
///       difStats    — |Stat − Stat2| (op) Numero.
///       difStatResto — para cada otro stat O: Stat − O (op) Numero.
/// </summary>
public sealed class Requisito
{
    [JsonPropertyName("tipo")] public string Tipo { get; set; } = "rango";
    [JsonPropertyName("op")] public string? Op { get; set; }
    [JsonPropertyName("rango")] public string? Rango { get; set; }
    [JsonPropertyName("meses")] public int? Meses { get; set; }
    [JsonPropertyName("stat")] public string? Stat { get; set; }
    [JsonPropertyName("stat2")] public string? Stat2 { get; set; }
    [JsonPropertyName("numero")] public int? Numero { get; set; }

    public static readonly string[] Tipos = ["rango", "edad", "edadOficial", "noCampeon", "statMasAlto", "statMasBajo", "stat", "difStats", "difStatResto"];
    public static readonly string[] Operadores = ["<", "<=", "=", ">=", ">", "!="];

    public static string NombreTipo(string tipo) => tipo switch
    {
        "rango" => T("Rango del monstruo", "Monster's rank"),
        "edad" => T("Edad del monstruo", "Monster's age"),
        "edadOficial" => T("Edad dentro del tope oficial del rango", "Age within the rank's official cap"),
        "noCampeon" => T("No haber ganado antes esta competencia", "Not a previous champion of this competition"),
        "statMasAlto" => T("Un stat es el más alto", "A stat is the highest"),
        "statMasBajo" => T("Un stat es el más bajo", "A stat is the lowest"),
        "stat" => T("Valor de un stat (o el total)", "A stat's value (or the total)"),
        "difStats" => T("Diferencia entre dos stats", "Difference between two stats"),
        "difStatResto" => T("Diferencia entre un stat y cada uno de los otros", "Difference between a stat and each of the others"),
        _ => tipo
    };

    public static string NombreOp(string? op) => op switch
    {
        "<" => T("menor a", "less than"), "<=" => T("menor o igual a", "at most"), "=" => T("igual a", "equal to"),
        ">=" => T("mayor o igual a", "at least"), ">" => T("mayor a", "greater than"), "!=" => T("distinto de", "not"),
        _ => op ?? "?"
    };

    /// <summary>El requisito en palabras, para el editor y la Kokedex.</summary>
    public string Texto(Competencia? c = null) => Tipo switch
    {
        "rango" => T($"Rango {NombreOp(Op)} {Rango}", $"Rank {NombreOp(Op)} {Rango}"),
        "edad" => T($"Edad {NombreOp(Op)} {Reglas.TextoEdad(Meses ?? 0)}", $"Age {NombreOp(Op)} {Reglas.TextoEdad(Meses ?? 0)}"),
        "edadOficial" => (Rango ?? c?.Rango) is { } r
            ? T($"Edad dentro del tope oficial del rango {r} de su especie", $"Age within its species' official rank {r} cap")
            : T("Edad dentro del tope oficial de su rango", "Age within its rank's official cap"),
        "noCampeon" => T("No haber ganado antes esta competencia", "Not a previous champion of this competition"),
        "statMasAlto" => T($"{Stats.Nombre(Stat ?? "")} es su stat más alto", $"{Stats.Nombre(Stat ?? "")} is its highest stat"),
        "statMasBajo" => T($"{Stats.Nombre(Stat ?? "")} es su stat más bajo", $"{Stats.Nombre(Stat ?? "")} is its lowest stat"),
        "stat" => $"{Stats.Nombre(Stat ?? "")} {NombreOp(Op)} {Numero}",
        "difStats" => T($"Diferencia entre {Stats.Nombre(Stat ?? "")} y {Stats.Nombre(Stat2 ?? "")} {NombreOp(Op)} {Numero}",
            $"Difference between {Stats.Nombre(Stat ?? "")} and {Stats.Nombre(Stat2 ?? "")} {NombreOp(Op)} {Numero}"),
        "difStatResto" => T($"{Stats.Nombre(Stat ?? "")} menos cada otro stat: {NombreOp(Op)} {Numero}",
            $"{Stats.Nombre(Stat ?? "")} minus each other stat: {NombreOp(Op)} {Numero}"),
        _ => Tipo
    };

    /// <summary>Qué le falta a un requisito para poder evaluarse, o null si está completo.</summary>
    public string? Incompleto()
    {
        bool Op_() => Op != null && Operadores.Contains(Op);
        bool StatOk(string? s, bool total = false) => s != null && (Stats.Claves.Contains(s) || (total && s == "total"));
        return Tipo switch
        {
            "rango" when !Op_() || Rango == null || !Reglas.Rangos.Contains(Rango) => T("elegí operador y rango", "pick operator and rank"),
            "edad" when !Op_() || Meses == null => T("elegí operador y edad", "pick operator and age"),
            "edadOficial" when Rango != null && !Reglas.Rangos.Contains(Rango) => T("rango inválido", "invalid rank"),
            "statMasAlto" or "statMasBajo" when !StatOk(Stat) => T("elegí el stat", "pick the stat"),
            "stat" when !StatOk(Stat, true) || !Op_() || Numero == null => T("elegí stat, operador y número", "pick stat, operator and number"),
            "difStats" when !StatOk(Stat) || !StatOk(Stat2) || Stat == Stat2 || !Op_() || Numero == null => T("elegí dos stats distintos, operador y número", "pick two different stats, operator and number"),
            "difStatResto" when !StatOk(Stat) || !Op_() || Numero == null => T("elegí stat, operador y número", "pick stat, operator and number"),
            _ when !Tipos.Contains(Tipo) => T("tipo desconocido", "unknown type"),
            _ => null
        };
    }
}

// =====================================================================================
// Formato
// =====================================================================================

/// <summary>
///     Una etapa de combates. Tipos:
///       liga         — todos contra todos (Vueltas: 1 o 2), por puntos.
///       grupos       — Grupos grupos, todos contra todos en cada uno; pasan los Clasifican primeros de cada grupo.
///       suizo        — Rondas rondas; cada ronda enfrenta a los de puntos parecidos, sin repetir rivales.
///       eliminatoria — cuadro (potencia de 2, se completa con vacíos); el que pierde queda afuera.
///       preliminar   — clasificación a una etapa de Cuadro plazas: si hay más participantes, los primeros según el
///                      orden entran directo y las últimas PlazasPreliminar plazas se juegan en preliminares, un todos
///                      contra todos (Vueltas, por puntos) entre los demás. Con orden por criterio, los empatados en el
///                      corte (el último que entraría directo con el primero que jugaría) van todos a los preliminares, y
///                      así las plazas en juego aumentan. Va primera y seguida de otra etapa (eliminatoria, liga…).
///     Una etapa que no es la última pasa Clasifican participantes (en grupos, por grupo) a la siguiente.
/// </summary>
public sealed class Etapa
{
    [JsonPropertyName("tipo")] public string Tipo { get; set; } = "eliminatoria";
    [JsonPropertyName("vueltas")] public int Vueltas { get; set; } = 1;
    [JsonPropertyName("grupos")] public int Grupos { get; set; } = 2;
    [JsonPropertyName("rondas")] public int Rondas { get; set; }
    [JsonPropertyName("clasifican")] public int Clasifican { get; set; } = 1;
    /// <summary>Preliminar: plazas de la etapa siguiente (la cantidad fija de participantes de la competencia).</summary>
    [JsonPropertyName("cuadro")] public int Cuadro { get; set; } = 16;

    /// <summary>Preliminar: cuántas de esas plazas se juegan en los preliminares (las últimas); el resto entra directo.</summary>
    [JsonPropertyName("plazasPreliminar")] public int PlazasPreliminar { get; set; } = 1;
    [JsonPropertyName("puntosVictoria")] public int PuntosVictoria { get; set; } = 3;
    [JsonPropertyName("puntosEmpate")] public int PuntosEmpate { get; set; } = 1;
    [JsonPropertyName("puntosDerrota")] public int PuntosDerrota { get; set; }

    /// <summary>Puntos por ganar por KO (null: los de una victoria).</summary>
    [JsonPropertyName("puntosVictoriaKo")] public int? PuntosVictoriaKo { get; set; }

    /// <summary>Puntos por perder por KO (null: los de una derrota).</summary>
    [JsonPropertyName("puntosDerrotaKo")] public int? PuntosDerrotaKo { get; set; }

    public int PuntosGanador(bool ko) => ko ? PuntosVictoriaKo ?? PuntosVictoria : PuntosVictoria;
    public int PuntosPerdedor(bool ko) => ko ? PuntosDerrotaKo ?? PuntosDerrota : PuntosDerrota;

    /// <summary>"victoria por KO 4, victoria 3, empate 2, derrota 1, derrota por KO 0".</summary>
    public string TextoPuntos()
    {
        var ko = PuntosVictoriaKo is { } v && v != PuntosVictoria || PuntosDerrotaKo is { } d && d != PuntosDerrota;
        return ko
            ? T($"victoria por KO {PuntosGanador(true)}, victoria {PuntosVictoria}, empate {PuntosEmpate}, derrota {PuntosDerrota}, derrota por KO {PuntosPerdedor(true)}",
                $"KO win {PuntosGanador(true)}, win {PuntosVictoria}, draw {PuntosEmpate}, loss {PuntosDerrota}, KO loss {PuntosPerdedor(true)}")
            : T($"victoria {PuntosVictoria}, empate {PuntosEmpate}, derrota {PuntosDerrota}", $"win {PuntosVictoria}, draw {PuntosEmpate}, loss {PuntosDerrota}");
    }
    [JsonPropertyName("orden")] public Orden Orden { get; set; } = new();

    public static readonly string[] Tipos = ["liga", "grupos", "suizo", "eliminatoria", "preliminar"];

    [JsonIgnore] public bool PorPuntos => Tipo is "liga" or "grupos" or "suizo" or "preliminar";

    public static string NombreTipo(string tipo) => tipo switch
    {
        "liga" => T("Liga (todos contra todos)", "League (round robin)"),
        "grupos" => T("Grupos (todos contra todos en cada grupo)", "Groups (round robin in each group)"),
        "suizo" => T("Sistema suizo", "Swiss system"),
        "eliminatoria" => T("Eliminatoria", "Knockout"),
        "preliminar" => T("Combates preliminares", "Preliminary fights"),
        _ => tipo
    };

    public string Texto() => Tipo switch
    {
        "liga" => T($"Liga, {(Vueltas == 2 ? "ida y vuelta" : "una vuelta")} ({TextoPuntos()})",
            $"League, {(Vueltas == 2 ? "home and away" : "single round")} ({TextoPuntos()})"),
        "grupos" => T($"{Grupos} grupos{(Vueltas == 2 ? " ida y vuelta" : "")}, pasan {Clasifican} por grupo ({TextoPuntos()})",
            $"{Grupos} groups{(Vueltas == 2 ? " home and away" : "")}, top {Clasifican} of each go through ({TextoPuntos()})"),
        "suizo" => T($"Sistema suizo, {(Rondas > 0 ? $"{Rondas} rondas" : "rondas según participantes")} ({TextoPuntos()})",
            $"Swiss system, {(Rondas > 0 ? $"{Rondas} rounds" : "rounds by participants")} ({TextoPuntos()})"),
        "eliminatoria" => T("Eliminatoria", "Knockout"),
        "preliminar" => TextoPreliminar(),
        _ => Tipo
    } + (Tipo == "preliminar" ? "" : $" — {Orden.Texto()}");

    /// <summary>"Clasificación a 4 plazas: 3 entran directo por …; la última se juega en preliminares, …".</summary>
    private string TextoPreliminar()
    {
        var k = Math.Clamp(PlazasPreliminar, 1, Math.Max(1, Cuadro));
        var directos = Cuadro - k;
        var porQue = Orden.Tipo == "criterio"
            ? T($"por {Orden.TextoCriterio()} ({(Orden.Descendente ? "de mayor a menor" : "de menor a mayor")})",
                $"by {Orden.TextoCriterio()} ({(Orden.Descendente ? "highest first" : "lowest first")})")
            : Orden.Tipo == "entrenador" ? T("por bombos de entrenador", "by trainer pots") : T("al azar", "at random");
        var ultimas = k == 1 ? T("la última plaza se juega", "the last place is played") : T($"las últimas {k} plazas se juegan", $"the last {k} places are played");
        var empate = Orden.Tipo == "criterio" && directos > 0
            ? T(". Si en el corte hay empate, los empatados también van a los preliminares", ". If there is a tie at the cut, the tied ones also go to the preliminaries")
            : "";
        return T($"Clasificación a {Cuadro} plazas: si hay más participantes, {(directos > 0 ? $"{directos} entran directo {porQue} y " : "")}{ultimas} en preliminares, todos contra todos{(Vueltas == 2 ? " ida y vuelta" : "")} entre los demás ({TextoPuntos()}){empate}",
            $"Qualification to {Cuadro} places: with more participants, {(directos > 0 ? $"{directos} go straight in {porQue} and " : "")}{ultimas} in preliminaries, round robin{(Vueltas == 2 ? " home and away" : "")} among the rest ({TextoPuntos()}){empate}");
    }
}

/// <summary>
///     Cómo se ordenan los participantes al sortear una etapa:
///       aleatorio  — al azar.
///       entrenador — bombos: un monstruo de cada entrenador en cada bombo, y al azar dentro del bombo; así los de un
///                    mismo entrenador quedan lo más separados posible (en grupos distintos, en mitades del cuadro).
///       criterio   — de mayor a menor (o menor a mayor) por Criterio: un stat, "total", "edad", "rango",
///                    "difStats" (|Stat − Stat2|: el orden de los stats no importa) o "difStatResto" (Stat − el más alto de los otros stats); en una etapa
///                    preliminar decide quiénes entran directo (los primeros) y quiénes juegan los preliminares;
///                    después, al azar.
///       clasificacion — en el orden en que llegan de la etapa anterior (los primeros de grupo como cabezas de serie).
/// </summary>
public sealed class Orden
{
    [JsonPropertyName("tipo")] public string Tipo { get; set; } = "aleatorio";
    [JsonPropertyName("criterio")] public string? Criterio { get; set; }
    [JsonPropertyName("descendente")] public bool Descendente { get; set; } = true;

    /// <summary>Criterio difStats / difStatResto: el stat al que se le resta.</summary>
    [JsonPropertyName("stat")] public string? Stat { get; set; }

    /// <summary>Criterio difStats: el otro stat (la diferencia es en valor absoluto).</summary>
    [JsonPropertyName("stat2")] public string? Stat2 { get; set; }

    public static readonly string[] Tipos = ["aleatorio", "entrenador", "criterio", "clasificacion"];
    public static readonly string[] Criterios = [.. Stats.Claves, "total", "edad", "rango", "difStats", "difStatResto"];

    public static string NombreCriterio(string criterio) => criterio switch
    {
        "difStats" => T("Diferencia entre dos stats", "Difference between two stats"),
        "difStatResto" => T("Diferencia entre un stat y el más alto de los demás", "Difference between a stat and the highest of the others"),
        _ => Stats.Nombre(criterio)
    };

    /// <summary>El criterio en palabras ("Poder menos Inteligencia").</summary>
    public string TextoCriterio() => Criterio switch
    {
        "difStats" => T($"la diferencia entre {Stats.Nombre(Stat ?? "?")} y {Stats.Nombre(Stat2 ?? "?")}", $"the difference between {Stats.Nombre(Stat ?? "?")} and {Stats.Nombre(Stat2 ?? "?")}"),
        "difStatResto" => T($"{Stats.Nombre(Stat ?? "?")} menos el más alto de los demás stats", $"{Stats.Nombre(Stat ?? "?")} minus the highest of the other stats"),
        _ => Stats.Nombre(Criterio ?? "total")
    };

    /// <summary>El valor por el que se ordena un monstruo.</summary>
    public int Valor(Ficha f) => Criterio switch
    {
        "difStats" => Math.Abs(f.Valor(Stat ?? "") - f.Valor(Stat2 ?? "")),
        "difStatResto" => f.Valor(Stat ?? "") - Stats.Claves.Where(s => s != Stat).Max(f.Valor),
        _ => f.Valor(Criterio ?? "total")
    };

    /// <summary>Qué le falta al criterio para poder ordenar, o null si está completo (o el orden no es por criterio).</summary>
    public string? Incompleto() => Tipo != "criterio" ? null
        : !Criterios.Contains(Criterio ?? "") ? T("elegí el criterio del orden", "pick the ordering criterion")
        : Criterio == "difStats" && (!Stats.Claves.Contains(Stat ?? "") || !Stats.Claves.Contains(Stat2 ?? "") || Stat == Stat2)
            ? T("elegí dos stats distintos para el orden", "pick two different stats for the order")
        : Criterio == "difStatResto" && !Stats.Claves.Contains(Stat ?? "") ? T("elegí el stat del orden", "pick the order's stat")
        : null;

    public static string NombreTipo(string tipo) => tipo switch
    {
        "aleatorio" => T("Aleatorio", "Random"),
        "entrenador" => T("Un monstruo de cada entrenador por bombo, después al azar", "One monster per trainer in each pot, then random"),
        "criterio" => T("Por un criterio, después al azar", "By a criterion, then random"),
        "clasificacion" => T("Según la etapa anterior (1.º contra último…)", "By the previous stage (1st against last…)"),
        _ => tipo
    };

    public string Texto() => Tipo == "criterio"
        ? T($"orden por {TextoCriterio()} {(Descendente ? "de mayor a menor" : "de menor a mayor")}",
            $"ordered by {TextoCriterio()} {(Descendente ? "highest first" : "lowest first")}")
        : Tipo == "entrenador" ? T("bombos por entrenador", "pots by trainer")
        : Tipo == "clasificacion" ? T("según la etapa anterior", "by the previous stage") : T("sorteo al azar", "random draw");
}

/// <summary>Formatos armados de antemano (se pueden ajustar después).</summary>
public static class Formatos
{
    public static readonly (string Nombre, Func<List<Etapa>> Etapas)[] Lista =
    [
        (T("Liga", "League"), () => [new Etapa { Tipo = "liga" }]),
        (T("Eliminatoria", "Knockout"), () => [new Etapa { Tipo = "eliminatoria" }]),
        (T("Eliminatoria con combates preliminares", "Knockout with preliminary fights"),
            () => [new Etapa { Tipo = "preliminar", Cuadro = 8, PlazasPreliminar = 1, Orden = new Orden { Tipo = "criterio", Criterio = "total" } }, new Etapa { Tipo = "eliminatoria" }]),
        (T("Sistema suizo", "Swiss system"), () => [new Etapa { Tipo = "suizo" }]),
        (T("2 grupos y final entre los campeones", "2 groups and a final between the winners"),
            () => [new Etapa { Tipo = "grupos", Grupos = 2, Clasifican = 1, Orden = new Orden { Tipo = "entrenador" } },
                new Etapa { Tipo = "eliminatoria", Orden = new Orden { Tipo = "clasificacion" } }]),
    ];
}

// =====================================================================================
// Instancias
// =====================================================================================

public sealed class Inscripto
{
    [JsonPropertyName("boveda")] public string Boveda { get; set; } = "";
    [JsonPropertyName("nombre")] public string Nombre { get; set; } = "";
    [JsonPropertyName("entrenador")] public string? Entrenador { get; set; }
    [JsonPropertyName("raza")] public string? Raza { get; set; }
    [JsonPropertyName("motivo")] public string? Motivo { get; set; }

    /// <summary>
    ///     Excepción otorgada a un descalificado (texto libre de quien organiza): participa aunque no cumpla los requisitos.
    ///     Motivo sigue diciendo qué no cumple.
    /// </summary>
    [JsonPropertyName("excepcion")] public string? Excepcion { get; set; }
}

public sealed class Instancia
{
    [JsonPropertyName("anio")] public int Anio { get; set; }

    /// <summary>Día real en que se juega (yyyy-MM-dd).</summary>
    [JsonPropertyName("fechaReal")] public string? FechaReal { get; set; }

    /// <summary>Ranura del juego (8..14) donde se armó la grabación para jugar los combates en modo VS.</summary>
    [JsonPropertyName("ranura")] public int? Ranura { get; set; }

    /// <summary>inscripcion, enCurso o terminada.</summary>
    [JsonPropertyName("estado")] public string Estado { get; set; } = "inscripcion";

    [JsonPropertyName("participantes")] public List<Inscripto> Participantes { get; set; } = [];
    [JsonPropertyName("descalificados")] public List<Inscripto> Descalificados { get; set; } = [];

    /// <summary>Las etapas sorteadas (una por etapa del formato que ya empezó).</summary>
    [JsonPropertyName("etapas")] public List<EtapaJugada> Etapas { get; set; } = [];

    [JsonPropertyName("campeon")] public string? Campeon { get; set; }
    [JsonPropertyName("subcampeon")] public string? Subcampeon { get; set; }

    public Inscripto? Participante(string? id) => id == null ? null : Participantes.FirstOrDefault(p => p.Boveda == id);

    public static string NombreEstado(string e) => e switch
    {
        "inscripcion" => T("Inscripción", "Registration"), "enCurso" => T("En curso", "In progress"), "terminada" => T("Terminada", "Finished"), _ => e
    };
}

public sealed class EtapaJugada
{
    /// <summary>Participantes de cada grupo (liga: uno solo; eliminatoria y preliminar: el orden del sorteo).</summary>
    [JsonPropertyName("grupos")] public List<List<string?>> Grupos { get; set; } = [];

    /// <summary>Los que entraron directo al cuadro (solo en preliminar).</summary>
    [JsonPropertyName("directos")] public List<string>? Directos { get; set; }

    [JsonPropertyName("rondas")] public List<List<Combate>> Rondas { get; set; } = [];

    /// <summary>Los que pasan a la etapa siguiente, en orden (se anota al terminar la etapa).</summary>
    [JsonPropertyName("clasificados")] public List<string>? Clasificados { get; set; }

    [JsonPropertyName("terminada")] public bool Terminada { get; set; }
}

/// <summary>Un combate. A o B null = vacío (el otro pasa sin pelear). Ganador: "a", "b" o "empate".</summary>
public sealed class Combate
{
    [JsonPropertyName("grupo")] public int Grupo { get; set; }
    [JsonPropertyName("a")] public string? A { get; set; }
    [JsonPropertyName("b")] public string? B { get; set; }
    [JsonPropertyName("ganador")] public string? Ganador { get; set; }
    [JsonPropertyName("ko")] public bool Ko { get; set; }
    [JsonPropertyName("vidaA")] public int? VidaA { get; set; }
    [JsonPropertyName("vidaB")] public int? VidaB { get; set; }

    [JsonIgnore] public bool Vacio => A == null || B == null;
    [JsonIgnore] public bool Jugado => Vacio || Ganador != null;

    /// <summary>El que pasa (en un combate con vacío, el que está).</summary>
    [JsonIgnore]
    public string? IdGanador => A == null ? B : B == null ? A : Ganador == "a" ? A : Ganador == "b" ? B : null;

    [JsonIgnore]
    public string? IdPerdedor => Vacio ? null : Ganador == "a" ? B : Ganador == "b" ? A : null;
}
