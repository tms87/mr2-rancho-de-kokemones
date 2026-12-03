using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using MRDX.Base.Mod.Interfaces;

namespace MRDX.Custom.Leagues;

/// <summary>
///     A league monster, as stored in the JSON files (one per monster). Contains exactly the fields of a
///     tournament rival record (60 bytes in taikai_en.flk).
/// </summary>
public sealed class LeagueMonster
{
    public static readonly string[] Leagues = ["S", "A", "B", "C", "D", "E"];

    [JsonPropertyName("nombre")] public string Name { get; set; } = "";
    /// <summary>S, A, B, C, D or E. Empty: decided by stat total (see LeagueForTotal).</summary>
    [JsonPropertyName("liga")] public string League { get; set; } = "";
    [JsonPropertyName("activo")] public bool Active { get; set; } = true;
    [JsonPropertyName("origen")] public string Origin { get; set; } = "";
    [JsonPropertyName("autor")] public string Author { get; set; } = "";

    [JsonPropertyName("razaPrincipal")] public MonsterGenus GenusMain { get; set; }
    [JsonPropertyName("razaSub")] public MonsterGenus GenusSub { get; set; }

    [JsonPropertyName("vida")] public ushort Life { get; set; }
    [JsonPropertyName("poder")] public ushort Power { get; set; }
    [JsonPropertyName("inteligencia")] public ushort Intelligence { get; set; }
    [JsonPropertyName("habilidad")] public ushort Skill { get; set; }
    [JsonPropertyName("velocidad")] public ushort Speed { get; set; }
    [JsonPropertyName("defensa")] public ushort Defense { get; set; }

    [JsonPropertyName("naturaleza")] public sbyte Nature { get; set; }
    [JsonPropertyName("miedo")] public byte Fear { get; set; }
    [JsonPropertyName("malcriado")] public byte Spoil { get; set; }

    /// <summary>
    ///     Technique positions (0-5 melee, 6-11 short, 12-17 medium, 18-23 long range), as in memory and in the save.
    ///     Exception: the originals (origen "original") keep the numbers of the tournament file (the technique's number in
    ///     the species' attack file), because they were read from there. The mod converts them when writing (Tecnicas.cs).
    /// </summary>
    [JsonPropertyName("tecnicas")] public List<int> Techniques { get; set; } = [];

    [JsonPropertyName("velocidadArena")] public byte ArenaSpeed { get; set; }
    [JsonPropertyName("agallas")] public byte GutsRate { get; set; }
    [JsonPropertyName("especiales")] public ushort BattleSpecials { get; set; }

    /// <summary>Edad en semanas al exportarlo (48 por año). Solo los exportados; null en los rivales hechos a mano.</summary>
    [JsonPropertyName("edad")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? AgeWeeks { get; set; }

    /// <summary>
    ///     Año del juego de la grabación de donde se exportó (de su fecha, "1010-01-1" → 1010). Las competencias lo
    ///     usan para pedir monstruos exportados en el año de la instancia. Null en los rivales hechos a mano.
    /// </summary>
    [JsonPropertyName("anio")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Year { get; set; }

    /// <summary>El año de una fecha de exportado ("1010-01-1"), o null si no es una fecha.</summary>
    public static int? AnioDeFecha(string? fecha) =>
        fecha != null && System.Text.RegularExpressions.Regex.Match(fecha, @"^(\d{3,5})-\d{1,2}-\d") is { Success: true } m ? int.Parse(m.Groups[1].Value) : null;

    /// <summary>Dónde estaba en la grabación exportada ("rancho", "congelador 3").</summary>
    [JsonPropertyName("lugar")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Place { get; set; }

    /// <summary>
    ///     El monstruo completo tal como está en la grabación (0x20C bytes: 8 de cabecera + el monstruo, en base64).
    ///     Con esto se arman las grabaciones de competencia (Reglas del rancho); los torneos no lo usan.
    /// </summary>
    [JsonPropertyName("crudo")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Raw { get; set; }

    [JsonIgnore] public string File { get; set; } = "";
    [JsonIgnore] public int StatTotal => Life + Power + Intelligence + Skill + Speed + Defense;

    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    /// <summary>League by stat total, for monsters without a league (for example, ones created by hand).</summary>
    public static string LeagueForTotal(int total) => total switch
    {
        >= 2800 => "S",
        >= 2000 => "A",
        >= 1550 => "B",
        >= 1150 => "C",
        >= 850 => "D",
        _ => "E"
    };

    public static LeagueMonster FromRecord(byte[] r)
    {
        var d = IBattleMonsterData.FromBytes(r);
        var techs = new List<int>();
        for (var i = 0; i < 24; i++)
            if ((d.TechsRaw & (1u << i)) != 0) techs.Add(i);
        return new LeagueMonster
        {
            Name = d.Name.Trim(),
            // Read from the tournament file: its techniques are the file's numbers, not positions (see Techniques).
            Origin = "original",
            GenusMain = d.GenusMain,
            GenusSub = d.GenusSub,
            Life = d.Life, Power = d.Power, Intelligence = d.Intelligence,
            Skill = d.Skill, Speed = d.Speed, Defense = d.Defense,
            Nature = d.Nature, Fear = d.Fear, Spoil = d.Spoil,
            Techniques = techs,
            ArenaSpeed = d.ArenaSpeed, GutsRate = d.GutsRate,
            BattleSpecials = (ushort)d.BattleSpecial
        };
    }

    /// <summary>
    ///     The 60-byte record. The techniques go as they are (bit N = number N): right for the originals; for the others the
    ///     mod replaces them with the tournament file's numbers (Tecnicas.cs).
    /// </summary>
    public byte[] ToRecord()
    {
        uint techs = 0;
        foreach (var t in Techniques)
            if (t is >= 0 and < 24) techs |= 1u << t;

        IBattleMonsterData d = new BattleMonsterData
        {
            Name = SafeName(Name),
            GenusMain = GenusMain, GenusSub = GenusSub,
            Life = Clamp(Life), Power = Clamp(Power), Intelligence = Clamp(Intelligence),
            Skill = Clamp(Skill), Speed = Clamp(Speed), Defense = Clamp(Defense),
            Nature = Nature, Fear = Fear, Spoil = Spoil,
            Techs = BitConverter.GetBytes(techs)[..3],
            TechsRaw = techs,
            ArenaSpeed = ArenaSpeed, GutsRate = GutsRate,
            BattleSpecial = (BattleSpecials)BattleSpecials
        };
        var o = d.Serialize();
        if (o.Length != 60) throw new InvalidDataException($"registro de {o.Length} bytes");
        return o;
    }

    private static ushort Clamp(ushort v) => Math.Clamp(v, (ushort)1, (ushort)999);

    /// <summary>Name that fits in the record (12 characters) and that the game alphabet can write.</summary>
    public static string SafeName(string name)
    {
        var n = (name ?? "").Trim();
        if (n.Length > 12) n = n[..12];
        try
        {
            if (n.AsMr2().AsBytes().Length <= 26) return n;
        }
        catch
        {
            // characters the game does not have: keep letters, numbers and spaces only
        }

        var clean = new string(n.Where(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or ' ').ToArray());
        return clean.Length > 0 ? clean : "Rival";
    }

    [JsonIgnore] public string Label =>$"{Name} ({GenusMain}/{GenusSub}, {StatTotal})";
}

/// <summary>
///     Un archivo de exportación (Exportados\"año-mes-semana Entrenador.json"): todos los monstruos de una grabación
///     (rancho y congelador) al guardarla. Lo lee el Editor Kokemon para sumarlos como rivales o a competencias.
/// </summary>
public sealed class ExportedSave
{
    [JsonPropertyName("formato")] public int Format { get; set; } = 1;
    [JsonPropertyName("entrenador")] public string? Trainer { get; set; }
    [JsonPropertyName("fecha")] public string Date { get; set; } = "";
    [JsonPropertyName("monstruos")] public List<LeagueMonster> Monsters { get; set; } = [];
}
