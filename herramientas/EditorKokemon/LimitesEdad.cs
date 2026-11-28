using System.Reflection;
using System.Text.Json.Nodes;

namespace EditorKokemon;

/// <summary>
///     Límites de edad de Rivales Kokemon (opciones AgeLimit* de liga.json): cada rango tiene una edad máxima para una
///     especie de vida típica, y cada especie la estira o acorta según cuánto vive. La misma cuenta que la Kokedex
///     (armarEdades en Kokedex.html):
///       modificador = vida ÷ AgeReferenceLifespan, redondeado de a 0,05 (la vida de la sub-raza con AgeLimitBySubBreed;
///                     si no, la mediana de las sub-razas de la especie);
///       con AgeLifeTypeAdjust, Precocious resta y LateBloom suma 0,10 en E y D y 0,05 en C y B;
///       tope (meses) = AgeLimit&lt;rango&gt; × modificador, redondeado (0 = sin límite).
///     La vida de cada sub-raza sale de configuracion\especies.json (incluido en el editor al compilar).
/// </summary>
public sealed class LimitesEdad
{
    private sealed record Especie(int P, int S, int Vida, int LifeType);

    private static readonly Lazy<List<Especie>> Datos = new(() =>
    {
        var res = new List<Especie>();
        try
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("EditorKokemon.especies.json");
            if (s == null) return res;
            foreach (var e in JsonNode.Parse(s)?["especies"]?.AsArray() ?? [])
                if (e != null) res.Add(new Especie((int)e["p"]!, (int)e["s"]!, (int)e["v"]!, (int?)e["t"] ?? 0));
        }
        catch
        {
            // sin datos no hay límites
        }

        return res;
    });

    private static readonly Dictionary<string, int> Defectos = new()
    {
        ["AgeReferenceLifespan"] = 350,
        ["AgeLimitE"] = 12, ["AgeLimitD"] = 18, ["AgeLimitC"] = 27, ["AgeLimitB"] = 36, ["AgeLimitA"] = 48, ["AgeLimitS"] = 0
    };

    private readonly JsonObject _config;

    /// <summary>Configuración de Rivales Kokemon en liga.json ("configuracion" → "MRDX.Custom.Leagues").</summary>
    public LimitesEdad(string raizLiga)
    {
        JsonObject? c = null;
        try { c = JsonNode.Parse(File.ReadAllText(Path.Combine(raizLiga, "liga.json")))?["configuracion"]?["MRDX.Custom.Leagues"] as JsonObject; }
        catch
        {
            // liga.json ilegible: valores por defecto
        }

        _config = c ?? new JsonObject();
    }

    private bool Si(string clave, bool defecto) => _config[clave] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : defecto;
    private int Num(string clave) => _config[clave] is JsonValue v && v.TryGetValue<int>(out var n) ? n : Defectos[clave];

    public bool Activos => Si("AgeLimitsEnabled", true) && Datos.Value.Count > 0;

    private static double? VidaEspecie(int p)
    {
        var vs = Datos.Value.Where(e => e.P == p).Select(e => e.Vida).Order().ToList();
        if (vs.Count == 0) return null;
        var m = vs.Count / 2;
        return vs.Count % 2 == 1 ? vs[m] : (vs[m - 1] + vs[m]) / 2.0;
    }

    private static int Redondear(double x) => (int)Math.Round(x, MidpointRounding.AwayFromZero);

    /// <summary>Edad máxima en meses de un monstruo en un rango (E a S), o null si no hay límite o no se conoce la raza.</summary>
    public int? Tope(int principal, int sub, string rango)
    {
        if (!Activos || !Defectos.ContainsKey("AgeLimit" + rango)) return null;
        var base_ = Num("AgeLimit" + rango);
        if (base_ <= 0) return null;
        var esp = Datos.Value.FirstOrDefault(e => e.P == principal && e.S == sub);
        double? vida = Si("AgeLimitBySubBreed", false) && esp != null ? esp.Vida : VidaEspecie(principal);
        if (vida == null) return null;
        var mod = Redondear(vida.Value * 20 / Math.Max(1, Num("AgeReferenceLifespan"))) * 5;
        if (Si("AgeLifeTypeAdjust", false) && esp != null)
            mod += (esp.LifeType == 1 ? -1 : esp.LifeType == 2 ? 1 : 0) * (rango switch { "E" or "D" => 10, "C" or "B" => 5, _ => 0 });
        return Redondear(base_ * mod / 100.0);
    }

    /// <summary>"1a 6m" (en meses).</summary>
    public static string Texto(int meses) => T($"{meses / 12}a {meses % 12}m", $"{meses / 12}y {meses % 12}m");
}
