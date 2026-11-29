using System.Diagnostics;
using System.Text.RegularExpressions;

namespace EditorKokemon;

/// <summary>
///     Exportados recibidos: los que suben los jugadores con "MR2 Subir exportados" quedan como issues (etiqueta
///     "exportado") y Editor Kokemon.bat los baja a recibidos\ ("#numero titulo.json"). Descartar un archivo cierra su
///     issue (queda en el historial de GitHub, pero no vuelve a aparecer) y lo borra de recibidos\.
/// </summary>
public sealed partial class Ventana
{
    // El repositorio de la liga (remoto origin): ahí llegan los issues de exportados.
    private string RepoGitHub => _repo.RepoGitHub ?? throw new InvalidOperationException(
        T("La liga no tiene un repositorio de GitHub (remoto origin).", "The league has no GitHub repository (origin remote)."));

    private string CarpetaRecibidos => Path.Combine(_repo.Raiz, "recibidos");

    private bool EsCarpetaRecibidos
    {
        get
        {
            try
            {
                return string.Equals(Path.GetFullPath(_carpetaExportados.Text.TrimEnd('\\')), Path.GetFullPath(CarpetaRecibidos),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }
    }

    private bool HayRecibidos() => Directory.Exists(CarpetaRecibidos) && Directory.GetFiles(CarpetaRecibidos, "#*.json").Length > 0;

    /// <summary>Un archivo de exportados de la lista de la izquierda.</summary>
    private sealed record ArchivoExportado(string Ruta, int Monstruos)
    {
        public string Nombre => Path.GetFileName(Ruta);
        public override string ToString() => $"{Path.GetFileNameWithoutExtension(Ruta)}  ({Monstruos})";
    }

    private List<Rival> _originales = [];
    private Dictionary<string, (int Min, int Max)> _rangos = [];

    private static int NumeroIssue(string archivo) =>
        Regex.Match(Path.GetFileName(archivo), @"^#(\d+) ") is { Success: true } m ? int.Parse(m.Groups[1].Value) : int.MaxValue;

    /// <summary>Abre el archivo elegido con el programa que tenga asociado Windows (para mirarlo entero).</summary>
    private void AbrirArchivo()
    {
        if (_listaArchivos.SelectedItem is not ArchivoExportado a) { Avisar(_avisoArchivos, T("Elegí un archivo de la lista.", "Pick a file from the list.")); return; }
        _avisoArchivos.Text = "";
        try
        {
            Process.Start(new ProcessStartInfo(a.Ruta) { UseShellExecute = true });
        }
        catch
        {
            // Sin programa asociado a .json: se muestra en la carpeta.
            Process.Start("explorer.exe", $"/select,\"{a.Ruta}\"");
        }
    }

    private void DescartarArchivo()
    {
        if (_listaArchivos.SelectedItem is not ArchivoExportado a) { Avisar(_avisoArchivos, T("Elegí un archivo de la lista.", "Pick a file from the list.")); return; }
        _avisoArchivos.Text = "";
        var archivo = a.Ruta;
        var nombre = a.Nombre;
        var monstruos = _exportados.Where(x => x.Archivo == archivo).Select(x => x.Nombre).ToList();
        var issue = Regex.Match(nombre, @"^#(\d+) ");
        if (issue.Success && _repo.RepoGitHub == null)
        {
            Avisar(_avisoArchivos, T($"{nombre} vino de un issue de GitHub, pero esta carpeta no está conectada al repositorio de la liga (no tiene remoto origin): no se puede cerrar el issue.",
                $"{nombre} came from a GitHub issue, but this folder isn't connected to the league repository (no origin remote): the issue can't be closed."));
            return;
        }

        var texto = T($"¿Descartar {nombre}?\n\nMonstruos: {string.Join(", ", monstruos)}.\n\n", $"Discard {nombre}?\n\nMonsters: {string.Join(", ", monstruos)}.\n\n") +
                    (issue.Success
                        ? T($"Se cierra el issue #{issue.Groups[1].Value} en GitHub (queda en el historial) y el archivo deja de aparecer. Los que ya guardaste en la bóveda o agregaste como rivales se quedan.",
                            $"Issue #{issue.Groups[1].Value} is closed on GitHub (it stays in the history) and the file stops showing up. The ones you already saved in the vault or added as rivals stay.")
                        : T("Es un archivo local (no vino de GitHub): se mueve a la subcarpeta \"descartados\".", "It's a local file (it didn't come from GitHub): it is moved to the \"descartados\" subfolder."));
        if (MessageBox.Show(texto, T("Descartar", "Discard"), MessageBoxButtons.YesNo) != DialogResult.Yes) return;

        if (issue.Success)
        {
            var (codigo, salida) = Gh("issue", "close", issue.Groups[1].Value, "--repo", RepoGitHub, "--comment",
                T("Revisado en el Editor Kokemon: ", "Reviewed in the Kokemon Editor: ") + (monstruos.Any(m => _lista.Concat(_boveda).Any(x => x.Nombre == m)) ? T("incorporado.", "added.") : T("descartado.", "discarded.")));
            if (codigo != 0)
            {
                Avisar(_avisoArchivos, T("No se pudo cerrar el issue en GitHub: ", "Could not close the issue on GitHub: ") + salida + T(" (¿Está instalado GitHub CLI y con la sesión iniciada? gh auth login)", " (Is GitHub CLI installed and signed in? gh auth login)"));
                return;
            }
        }

        if (issue.Success) File.Delete(archivo);
        else
        {
            var descartados = Path.Combine(Path.GetDirectoryName(archivo)!, "descartados");
            Directory.CreateDirectory(descartados);
            File.Move(archivo, Path.Combine(descartados, nombre), true);
        }

        CargarRivales();
        Avisar(_avisoArchivos, T($"Descartado {nombre}.", $"Discarded {nombre}."));
    }

    private (int Codigo, string Salida) Gh(params string[] args)
    {
        var psi = new ProcessStartInfo("gh") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        try
        {
            using var proc = Process.Start(psi)!;
            var salida = proc.StandardOutput.ReadToEnd() + proc.StandardError.ReadToEnd();
            proc.WaitForExit();
            return (proc.ExitCode, salida.Trim());
        }
        catch (Exception e)
        {
            return (-1, T("No se pudo ejecutar gh: ", "Could not run gh: ") + e.Message);
        }
    }
}
