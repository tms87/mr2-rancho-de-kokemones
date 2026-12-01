using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MRDX.Custom.Leagues;
using BovedaLiga = MRDX.Custom.Leagues.Boveda;

namespace EditorKokemon;

/// <summary>Un monstruo de la lista de rivales (un .json de Rivales Kokemon).</summary>
public sealed class Rival
{
    public required string Archivo { get; init; }

    /// <summary>Los datos del monstruo. En una referencia a la bóveda, los del monstruo con los de la referencia encima.</summary>
    public required JsonObject Datos { get; init; }

    /// <summary>Si el archivo es una referencia a la bóveda ({"boveda": id, liga, versión}), el id del monstruo.</summary>
    public string? BovedaId { get; init; }

    /// <summary>La referencia tal como está en el archivo (solo en una referencia a la bóveda).</summary>
    public JsonObject? Enlace { get; init; }

    /// <summary>Entrenador de la grabación de donde se exportó (vacío en los originales y los cargados antes).</summary>
    public string Entrenador => (string?)Datos["entrenador"] ?? "";

    /// <summary>Número del issue de GitHub por el que llegó (si vino de "MR2 Subir exportados").</summary>
    public int? Issue => (int?)Datos["issue"];

    /// <summary>Si sale en el sorteo de su liga ("activo": false lo saca sin borrar el archivo).</summary>
    public bool Activo => (bool?)Datos["activo"] ?? true;

    /// <summary>La liga del monstruo en la bóveda (la que alcanzó en el juego), aunque como rival esté en otra.</summary>
    public string LigaOriginal { get; init; } = "";

    public string Origen => Issue is { } n ? $"#{n}" : "";

    /// <summary>Si trae el monstruo completo ("crudo"), su único dato editable además de la liga es el nombre.</summary>
    public bool Completo => Datos["crudo"] != null;

    /// <summary>
    ///     Nombre como rival. Se puede cambiar (p. ej. para distinguir al mismo monstruo campeón de la E con 1 año y
    ///     su versión adulta); los bytes del monstruo ("crudo") no se tocan.
    /// </summary>
    public string Nombre { get => (string?)Datos["nombre"] ?? ""; set => Datos["nombre"] = value; }

    /// <summary>
    ///     Versión del monstruo (p. ej. "Campeón E" o "Definitivo"): distingue distintas instancias del mismo monstruo
    ///     (el nombre, de hasta 12 letras, es el del juego). Lo que no se puede repetir es nombre + versión.
    /// </summary>
    public string Version
    {
        get => ((string?)Datos["version"] ?? "").Trim();
        set
        {
            if (string.IsNullOrWhiteSpace(value)) Datos.Remove("version");
            else Datos["version"] = value.Trim();
        }
    }

    /// <summary>Como se muestra: "Angie (Campeón E)", o solo el nombre si no tiene versión.</summary>
    public string Etiqueta => Version == "" ? Nombre : $"{Nombre} ({Version})";

    /// <summary>Cómo lo nombran los torneos (participantes fijos): el nombre, o el archivo si tiene versión.</summary>
    public string Referencia => Version == "" ? Nombre : Path.GetFileNameWithoutExtension(NombreArchivo());
    public string Liga { get => ((string?)Datos["liga"] ?? "").Trim().ToUpperInvariant(); set => Datos["liga"] = value; }
    public string Raza => $"{Datos["razaPrincipal"]}/{Datos["razaSub"]}";
    public int Especiales => (int?)Datos["especiales"] ?? 0;

    public int Total => new[] { "vida", "poder", "inteligencia", "habilidad", "velocidad", "defensa" }
        .Sum(k => (int?)Datos[k] ?? 0);

    /// <summary>Nombre de archivo como lo arma Rivales Kokemon: Nombre_Principal-Sub.json.</summary>
    public string NombreArchivo()
    {
        var invalidos = Path.GetInvalidFileNameChars();
        string Limpio(string s) => new string(s.Where(c => !invalidos.Contains(c)).ToArray()).Trim();
        var n = Limpio(Nombre);
        var v = Version == "" ? "" : $" ({Limpio(Version)})";
        return $"{(n == "" ? "monstruo" : n)}{v}_{Datos["razaPrincipal"]}-{Datos["razaSub"]}.json";
    }

    public static Rival Leer(string archivo) => new()
    {
        Archivo = archivo,
        Datos = JsonNode.Parse(File.ReadAllText(archivo))!.AsObject()
    };

    public void Guardar(string archivo) =>
        File.WriteAllText(archivo, Datos.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n", new UTF8Encoding(false));
}

/// <summary>La copia local del repositorio de la liga y sus carpetas de contenido.</summary>
public sealed class Repo
{
    public string Raiz { get; }
    public string Jugadores => Path.Combine(Raiz, @"rivales\jugadores");
    public string Originales => Path.Combine(Raiz, @"rivales\originales");
    public string Torneos => Path.Combine(Raiz, @"torneos\torneos.json");
    public string Imagenes => Path.Combine(Raiz, @"torneos\imagenes");
    public string Competencias => Path.Combine(Raiz, "competencias");

    /// <summary>Las competencias de la liga (configuración, instancias por año y resultados), una por archivo.</summary>
    public string Definiciones => Path.Combine(Competencias, "definiciones");

    /// <summary>
    ///     Todos los monstruos de la liga, un archivo por monstruo: los rivales (originales y de jugadores) y los
    ///     participantes de las competencias son referencias a ella.
    /// </summary>
    public string Boveda => Path.Combine(Raiz, "boveda");

    public string Rivales => Path.Combine(Raiz, "rivales");

    /// <summary>Carpetas y archivos que sube el botón "Subir" (el contenido de la liga).</summary>
    public string[] Contenido => ["rivales", "torneos", "competencias", "boveda", "liga.json"];

    /// <summary>
    ///     Valor del botón Depurar de la pestaña Rivales (cuántos rivales deja en cada liga). Lo guarda el editor en
    ///     liga.json ("editor" → "depurarRivales"); por defecto 50.
    /// </summary>
    public int DepurarRivales
    {
        get
        {
            try { return (int?)JsonNode.Parse(File.ReadAllText(Path.Combine(Raiz, "liga.json")))?["editor"]?["depurarRivales"] ?? 50; }
            catch { return 50; }
        }
        set
        {
            var archivo = Path.Combine(Raiz, "liga.json");
            var liga = JsonNode.Parse(File.ReadAllText(archivo))!.AsObject();
            if (liga["editor"] is not JsonObject editor) liga["editor"] = editor = new JsonObject();
            editor["depurarRivales"] = value;
            File.WriteAllText(archivo, liga.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).Replace("\r\n", "\n") + "\n", new UTF8Encoding(false));
        }
    }

    /// <summary>Idioma de la liga (liga.json): el del editor.</summary>
    public string Idioma { get; }

    /// <summary>Repositorio de GitHub de la liga ("usuario/repo"), del remoto origin; null si no tiene.</summary>
    public string? RepoGitHub { get; }

    public Repo(string raiz)
    {
        Raiz = raiz;
        try { Idioma = (string?)JsonNode.Parse(File.ReadAllText(Path.Combine(raiz, "liga.json")))?["idioma"] ?? "es"; }
        catch { Idioma = "es"; }
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("git", "remote get-url origin")
                { WorkingDirectory = raiz, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            using var p = System.Diagnostics.Process.Start(psi)!;
            var url = p.StandardOutput.ReadToEnd().Trim();
            p.WaitForExit();
            var m = System.Text.RegularExpressions.Regex.Match(url, @"github\.com[:/]([^/]+/[^/]+?)(\.git)?$");
            if (m.Success) RepoGitHub = m.Groups[1].Value;
        }
        catch
        {
            // sin git o sin remoto: se puede editar igual, pero no subir ni cerrar issues
        }
    }

    /// <summary>Busca la raíz del repositorio de la liga (la carpeta con liga.json) desde una carpeta.</summary>
    public static string? Buscar(string desde)
    {
        for (var d = new DirectoryInfo(desde); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "liga.json"))) return d.FullName;
        return null;
    }

    /// <summary>
    ///     Rivales de una carpeta. Un archivo puede ser un rival (un monstruo) o un exportado de grabación
    ///     ("fecha Entrenador.json", con "monstruos"): en ese caso cada monstruo es un rival.
    /// </summary>
    public List<Rival> LeerRivales(string carpeta)
    {
        var res = new List<Rival>();
        if (!Directory.Exists(carpeta)) return res;
        foreach (var f in Directory.GetFiles(carpeta, "*.json"))
        {
            try
            {
                var o = JsonNode.Parse(File.ReadAllText(f))!.AsObject();
                if (o["monstruos"] is JsonArray lista)
                {
                    var de = $"exportado {o["fecha"]}{(o["entrenador"] is { } e ? $" de {e}" : "")}";
                    foreach (var m in lista.OfType<JsonObject>())
                    {
                        var datos = m.DeepClone().AsObject();
                        datos["origen"] = $"{de} ({datos["lugar"]})";
                        datos.Remove("lugar");
                        if (o["entrenador"] is { } entrenador) datos["entrenador"] = (string?)entrenador;
                        // Recibidos de GitHub: "#123 fecha Entrenador.json" → issue 123.
                        var issue = System.Text.RegularExpressions.Regex.Match(Path.GetFileName(f), @"^#(\d+) ");
                        if (issue.Success) datos["issue"] = int.Parse(issue.Groups[1].Value);
                        res.Add(new Rival { Archivo = f, Datos = datos });
                    }
                }
                else if (BovedaLiga.Id(o) is { } id)
                {
                    // La versión de un rival es la suya, no la que tenga el monstruo en la bóveda.
                    var datos = BovedaLiga.Resolver(o, Boveda);
                    if (o["version"] == null) datos.Remove("version");
                    var ligaOriginal = ((string?)BovedaLiga.Leer(ArchivoBoveda(id))["liga"] ?? "").Trim().ToUpperInvariant();
                    res.Add(new Rival { Archivo = f, Datos = datos, BovedaId = id, Enlace = o, LigaOriginal = ligaOriginal });
                }
                else if (o["nombre"] != null) res.Add(new Rival { Archivo = f, Datos = o, LigaOriginal = ((string?)o["liga"] ?? "").Trim().ToUpperInvariant() });
            }
            catch
            {
                // archivo inválido: se ignora
            }
        }

        return res;
    }

    // ---- Bóveda ----

    public string ArchivoBoveda(string id) => Path.Combine(Boveda, id + ".json");

    public static string IdDe(Rival deBoveda) => Path.GetFileNameWithoutExtension(deBoveda.Archivo);

    /// <summary>
    ///     Guarda un monstruo nuevo en la bóveda (sin lo propio de un rival: activo, issue) y devuelve su id. La versión es
    ///     la de la bóveda: distingue dos instancias del mismo monstruo, por ejemplo exportado en 1005 y en 1010.
    /// </summary>
    public string GuardarEnBoveda(JsonObject datos, string version = "")
    {
        var m = datos.DeepClone().AsObject();
        foreach (var k in new[] { "version", "activo", "issue", BovedaLiga.Campo }) m.Remove(k);
        var r = new Rival { Archivo = "", Datos = m };
        r.Version = version;
        Directory.CreateDirectory(Boveda);
        // Dos monstruos con el mismo nombre y raza (de distintos jugadores, o el mismo más grande): "Nombre_X-Y 2".
        var baseNombre = Path.GetFileNameWithoutExtension(r.NombreArchivo());
        var id = baseNombre;
        for (var n = 2; File.Exists(ArchivoBoveda(id)); n++) id = $"{baseNombre} {n}";
        r.Guardar(ArchivoBoveda(id));
        return id;
    }

    /// <summary>Un rival que es un monstruo de la bóveda: solo la referencia y lo propio del rival.</summary>
    public static JsonObject Enlace(string id, string liga, string version, bool activo = true)
    {
        var o = new JsonObject { [BovedaLiga.Campo] = id, ["liga"] = liga };
        if (version.Trim() != "") o["version"] = version.Trim();
        if (!activo) o["activo"] = false;
        return o;
    }

    /// <summary>Un monstruo de una grabación con el formato de la bóveda (el mismo que exporta Rivales Kokemon).</summary>
    public static JsonObject DesdeCrudo(byte[] crudo, string lugar)
    {
        var m = Exportacion.Monstruo(crudo, lugar) ?? throw new InvalidDataException(T("lugar vacío", "empty place"));
        return JsonSerializer.SerializeToNode(m, LeagueMonster.Json)!.AsObject();
    }

    /// <summary>Dónde se usa cada monstruo de la bóveda, por id: "rival …" o "competencia NN".</summary>
    public Dictionary<string, List<string>> Usos()
    {
        var res = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        void Anotar(string id, string uso)
        {
            if (!res.TryGetValue(id, out var l)) res[id] = l = [];
            l.Add(uso);
        }

        foreach (var f in Directory.Exists(Rivales) ? Directory.GetFiles(Rivales, "*.json", SearchOption.AllDirectories) : [])
            try
            {
                var o = BovedaLiga.Leer(f);
                var nombre = Path.GetFileNameWithoutExtension(f);
                // Un original quitado de los rivales sigue apuntando a la bóveda (para poder volver a sumarlo).
                if (BovedaLiga.Id(o) is { } id)
                    Anotar(id, (bool?)o["activo"] == false ? T($"quitado de los rivales ({nombre})", $"removed from the rivals ({nombre})") : T($"rival {nombre}", $"rival {nombre}"));
            }
            catch
            {
                // archivo inválido: no usa nada
            }

        foreach (var f in Directory.Exists(Competencias) ? Directory.GetFiles(Competencias, "competencia*.json") : [])
            try
            {
                foreach (var p in BovedaLiga.Leer(f)["participantes"]?.AsArray() ?? [])
                    if (p is JsonObject po && BovedaLiga.Id(po) is { } id)
                        Anotar(id, T($"competencia {Path.GetFileNameWithoutExtension(f)[^2..]}", $"competition {Path.GetFileNameWithoutExtension(f)[^2..]}"));
            }
            catch
            {
                // archivo inválido: no usa nada
            }

        foreach (var f in Directory.Exists(Definiciones) ? Directory.GetFiles(Definiciones, "*.json") : [])
            try
            {
                var c = EditorKokemon.Torneo.Competencia.Leer(f);
                foreach (var i in c.Instancias)
                foreach (var p in i.Participantes.Concat(i.Descalificados))
                    Anotar(p.Boveda, $"{c.Nombre} {i.Anio}");
            }
            catch
            {
                // archivo inválido: no usa nada
            }

        return res;
    }

    /// <summary>Rivales y participantes de competencias que todavía tienen los datos adentro, en vez de una referencia.</summary>
    public int FueraDeBoveda()
    {
        var n = 0;
        foreach (var f in Directory.Exists(Rivales) ? Directory.GetFiles(Rivales, "*.json", SearchOption.AllDirectories) : [])
            try
            {
                var o = BovedaLiga.Leer(f);
                if (BovedaLiga.Id(o) == null && o["nombre"] != null) n++;
            }
            catch
            {
                // archivo inválido
            }

        foreach (var f in Directory.Exists(Competencias) ? Directory.GetFiles(Competencias, "competencia*.json") : [])
            try
            {
                n += (BovedaLiga.Leer(f)["participantes"]?.AsArray() ?? []).Count(p => p is JsonObject po && BovedaLiga.Id(po) == null && po["crudo"] != null);
            }
            catch
            {
                // archivo inválido
            }

        return n;
    }

    /// <summary>
    ///     Pasa a la bóveda todos los monstruos que todavía no están: los rivales (originales y de jugadores) quedan como
    ///     referencias con su liga y su versión, y los participantes de las competencias como referencias. Si el
    ///     monstruo ya está en la bóveda (mismos bytes o, sin ellos, mismo nombre, razas y stats), se usa ese.
    ///     Devuelve cuántos archivos cambió y cuántos monstruos nuevos guardó en la bóveda.
    /// </summary>
    public (int Archivos, int Nuevos) MigrarABoveda()
    {
        var boveda = LeerRivales(Boveda).Select(r => (Id: IdDe(r), r.Datos)).ToList();
        var nuevos = 0;
        string[] stats = ["vida", "poder", "inteligencia", "habilidad", "velocidad", "defensa"];

        bool Mismo(JsonObject a, JsonObject b) => a["crudo"] != null || b["crudo"] != null
            ? (string?)a["crudo"] == (string?)b["crudo"]
            : new[] { "nombre", "razaPrincipal", "razaSub", "entrenador" }.All(k => a[k]?.ToJsonString() == b[k]?.ToJsonString())
              && stats.All(k => (int?)a[k] == (int?)b[k]);

        string IdPara(JsonObject datos)
        {
            var igual = boveda.FirstOrDefault(b => Mismo(b.Datos, datos));
            if (igual.Id != null) return igual.Id;
            var id = GuardarEnBoveda(datos);
            boveda.Add((id, BovedaLiga.Leer(ArchivoBoveda(id))));
            nuevos++;
            return id;
        }

        var archivos = 0;
        // Primero los originales: así los monstruos del juego quedan con el nombre de archivo más corto.
        var rivales = Directory.Exists(Rivales) ? Directory.GetFiles(Rivales, "*.json", SearchOption.AllDirectories) : [];
        foreach (var f in rivales.OrderBy(f => f.StartsWith(Originales, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(f => f))
        {
            JsonObject o;
            try { o = BovedaLiga.Leer(f); }
            catch { continue; }
            if (BovedaLiga.Id(o) != null || o["nombre"] == null || o["monstruos"] != null) continue;
            var r = new Rival { Archivo = f, Datos = o };
            new Rival { Archivo = f, Datos = Enlace(IdPara(o), (string?)o["liga"] ?? "", r.Version, (bool?)o["activo"] ?? true) }.Guardar(f);
            archivos++;
        }

        foreach (var f in Directory.Exists(Competencias) ? Directory.GetFiles(Competencias, "competencia*.json") : [])
        {
            JsonObject o;
            try { o = BovedaLiga.Leer(f); }
            catch { continue; }
            if (o["participantes"] is not JsonArray lista) continue;
            var cambio = false;
            for (var i = 0; i < lista.Count; i++)
            {
                if (lista[i] is not JsonObject p || BovedaLiga.Id(p) != null || (string?)p["crudo"] is not { } crudo) continue;
                var datos = boveda.FirstOrDefault(b => (string?)b.Datos["crudo"] == crudo).Id is { } ya
                    ? ya
                    : IdPara(DesdeCrudo(Convert.FromBase64String(crudo), (string?)p["origen"] ?? Path.GetFileNameWithoutExtension(f)));
                lista[i] = new JsonObject { [BovedaLiga.Campo] = datos };
                cambio = true;
            }

            if (!cambio) continue;
            File.WriteAllText(f, o.ToJsonString(Grabaciones.Json) + "\n", new UTF8Encoding(false));
            archivos++;
        }

        return (archivos, nuevos);
    }

    /// <summary>Rango de suma de stats de los rivales originales de cada liga.</summary>
    public Dictionary<string, (int Min, int Max)> RangosOriginales()
    {
        var res = new Dictionary<string, (int, int)>();
        foreach (var g in LeerRivales(Originales).GroupBy(r => r.LigaOriginal != "" ? r.LigaOriginal : r.Liga))
            res[g.Key] = (g.Min(r => r.Total), g.Max(r => r.Total));
        return res;
    }
}

/// <summary>
///     torneos.json: se conservan los comentarios del principio (la explicación de cada campo) y el resto se escribe
///     con un formato fijo (listas cortas en una línea).
/// </summary>
public sealed class ArchivoTorneos
{
    public string Encabezado { get; private set; } = "{\n";
    public JsonObject Raiz { get; private set; } = new();
    public JsonArray Torneos => Raiz["torneos"] as JsonArray ?? (JsonArray)(Raiz["torneos"] = new JsonArray());

    public static ArchivoTorneos Leer(string archivo)
    {
        var texto = File.ReadAllText(archivo).Replace("\r\n", "\n");
        var i = texto.IndexOf("  \"torneos\"", StringComparison.Ordinal);
        var raiz = JsonNode.Parse(texto, null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })!.AsObject();
        return new ArchivoTorneos { Encabezado = i > 0 ? texto[..i] : "{\n", Raiz = raiz };
    }

    public void Guardar(string archivo)
    {
        var sb = new StringBuilder(Encabezado);
        var props = Raiz.ToList();
        for (var k = 0; k < props.Count; k++)
        {
            sb.Append($"  \"{props[k].Key}\": ");
            Escribir(sb, props[k].Value, 1);
            sb.Append(k < props.Count - 1 ? ",\n" : "\n");
        }

        sb.Append("}\n");
        File.WriteAllText(archivo, sb.ToString(), new UTF8Encoding(false));
    }

    private static bool Simple(JsonNode? n) => n is null or JsonValue || (n is JsonArray a && a.All(x => x is null or JsonValue))
                                                || (n is JsonObject o && o.Count <= 2 && o.All(p => p.Value is JsonValue));

    private static void Escribir(StringBuilder sb, JsonNode? n, int nivel)
    {
        var sangria = new string(' ', nivel * 2);
        switch (n)
        {
            case null:
                sb.Append("null");
                break;
            case JsonValue v:
                sb.Append(v.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
                break;
            case JsonArray a when a.Count == 0:
                sb.Append("[]");
                break;
            case JsonArray a when a.All(x => x is null or JsonValue) && a.Count <= 12:
                sb.Append('[');
                for (var k = 0; k < a.Count; k++) { if (k > 0) sb.Append(", "); Escribir(sb, a[k], nivel); }
                sb.Append(']');
                break;
            case JsonArray a when a.All(x => x is null or JsonValue):
                // listas largas (p. ej. números de Disc Chips): de a 16 por línea
                sb.Append("[\n");
                for (var k = 0; k < a.Count; k += 16)
                {
                    sb.Append(sangria + "  ");
                    var trozo = a.Skip(k).Take(16).ToList();
                    for (var j = 0; j < trozo.Count; j++) { if (j > 0) sb.Append(", "); Escribir(sb, trozo[j], nivel); }
                    sb.Append(k + 16 < a.Count ? ",\n" : "\n");
                }
                sb.Append(sangria + "]");
                break;
            case JsonArray a:
                sb.Append("[\n");
                for (var k = 0; k < a.Count; k++)
                {
                    sb.Append(sangria + "  ");
                    Escribir(sb, a[k], nivel + 1);
                    sb.Append(k < a.Count - 1 ? ",\n" : "\n");
                }
                sb.Append(sangria + "]");
                break;
            case JsonObject o when Simple(o) && o.Count <= 2:
                sb.Append("{ ");
                var i = 0;
                foreach (var p in o) { if (i++ > 0) sb.Append(", "); sb.Append($"\"{p.Key}\": "); Escribir(sb, p.Value, nivel); }
                sb.Append(" }");
                break;
            case JsonObject o:
                sb.Append("{\n");
                var lista = o.ToList();
                for (var k = 0; k < lista.Count; k++)
                {
                    sb.Append($"{sangria}  \"{lista[k].Key}\": ");
                    Escribir(sb, lista[k].Value, nivel + 1);
                    sb.Append(k < lista.Count - 1 ? ",\n" : "\n");
                }
                sb.Append(sangria + "}");
                break;
        }
    }
}
