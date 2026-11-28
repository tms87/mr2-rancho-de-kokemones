using System.Text.Json;
using System.Text.Json.Nodes;

namespace MRDX.Custom.Leagues;

/// <summary>
///     La bóveda de la liga: todos sus monstruos, un archivo por monstruo (Boveda\&lt;id&gt;.json, con el formato de un
///     rival). Es la única fuente de los datos de cada monstruo: los rivales y los participantes de las competencias son
///     referencias a ella, {"boveda": "&lt;id&gt;", ...}, y sus demás campos (liga, versión, activo) pisan los del
///     monstruo. Un archivo sin "boveda" se lee tal cual (el formato de antes, o un rival personal hecho a mano).
///     La comparten Rivales Kokemon y Reglas del rancho (enlazado en su proyecto).
/// </summary>
public static class Boveda
{
    public const string Campo = "boveda";

    /// <summary>Carpeta de la bóveda en la instalación: Mods\MRDX.Custom.Leagues\Boveda (la sincroniza el lanzador).</summary>
    public static string Carpeta(string dirModLeagues) => Path.Combine(dirModLeagues, "Boveda");

    private static readonly JsonDocumentOptions Opciones = new()
        { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    public static JsonObject Leer(string archivo) =>
        JsonNode.Parse(File.ReadAllText(archivo), documentOptions: Opciones) as JsonObject
        ?? throw new InvalidDataException("no es un objeto JSON");

    /// <summary>El id de la bóveda al que apunta una referencia, o null si no es una referencia.</summary>
    public static string? Id(JsonObject o) =>
        o[Campo] is JsonValue v && v.TryGetValue<string>(out var id) && id.Trim() != "" ? id.Trim() : null;

    /// <summary>
    ///     Si es una referencia, el monstruo de la bóveda con los demás campos de la referencia encima; si no, el mismo
    ///     objeto. Falla si el monstruo no está en la bóveda.
    /// </summary>
    public static JsonObject Resolver(JsonObject o, string? carpeta)
    {
        var id = Id(o);
        if (id == null) return o;
        if (Path.GetFileName(id) != id) throw new InvalidDataException($"referencia a la bóveda inválida: \"{id}\"");
        var archivo = carpeta == null ? null : Path.Combine(carpeta, id + ".json");
        if (archivo == null || !File.Exists(archivo)) throw new InvalidDataException($"\"{id}\" no está en la bóveda");
        var m = Leer(archivo);
        foreach (var (k, v) in o)
            if (k != Campo)
                m[k] = v?.DeepClone();
        return m;
    }
}
