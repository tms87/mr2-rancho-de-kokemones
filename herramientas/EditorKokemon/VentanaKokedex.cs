using System.Diagnostics;

namespace EditorKokemon;

/// <summary>
///     La Kokedex de la liga vista desde el editor: se arma con el código del Rancho que usa el editor
///     (herramientas\kokedex-desarrollo.ps1) y los datos de la liga tal como están en disco. Se vuelve a armar sola cada
///     vez que se guarda una competencia o un resultado (alcanza con recargar el navegador), y el botón "Ver en la
///     Kokedex" la abre. Se escribe junto al editor compilado (en TEMP), no en la liga.
/// </summary>
public sealed partial class Ventana
{
    /// <summary>La carpeta del código del Rancho (la pasa editor.ps1); sin ella, la de rancho-local.txt de la liga.</summary>
    public static string? FuenteRancho { get; set; }

    private bool _kokedexArmando, _kokedexOtraVez, _kokedexAbrir;

    private string? CarpetaRancho()
    {
        if (FuenteRancho is { Length: > 0 } f && Directory.Exists(f)) return f;
        var local = Path.Combine(_repo.Raiz, "rancho-local.txt");
        if (!File.Exists(local)) return null;
        var ruta = File.ReadAllLines(local).Select(l => l.Trim()).FirstOrDefault(l => l != "");
        return ruta != null && Directory.Exists(ruta) ? ruta : null;
    }

    private static string ArchivoKokedex =>
        Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)) ?? AppContext.BaseDirectory, "Kokedex.html");

    /// <summary>Arma la Kokedex en segundo plano; si ya se está armando, la vuelve a armar al terminar.</summary>
    private void ArmarKokedex(bool abrir, Label? aviso = null)
    {
        _kokedexAbrir |= abrir;
        if (_kokedexArmando) { _kokedexOtraVez = true; return; }
        var rancho = CarpetaRancho();
        var script = rancho == null ? null : Path.Combine(rancho, @"herramientas\kokedex-desarrollo.ps1");
        if (script == null || !File.Exists(script))
        {
            if (abrir && aviso != null)
                Avisar(aviso, T("No encuentro el código del Rancho para armar la Kokedex (abrí el editor con \"Editor Kokemon.bat\").",
                    "Can't find the Rancho source to build the Kokedex (open the editor with \"Editor Kokemon.bat\")."));
            _kokedexAbrir = false;
            return;
        }

        _kokedexArmando = true;
        if (abrir && aviso != null) aviso.Text = T("Armando la Kokedex…", "Building the Kokedex…");
        var raiz = _repo.Raiz;
        Task.Run(() =>
        {
            var psi = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            foreach (var a in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script, "-Liga", raiz, "-Salida", ArchivoKokedex, "-NoAbrir" })
                psi.ArgumentList.Add(a);
            try
            {
                using var p = Process.Start(psi)!;
                var salida = p.StandardOutput.ReadToEndAsync();
                var error = p.StandardError.ReadToEnd();
                p.WaitForExit();
                return (Ok: p.ExitCode == 0, Error: (error.Trim() is { Length: > 0 } e ? e : salida.Result).Trim());
            }
            catch (Exception e) { return (Ok: false, Error: e.Message); }
        }).ContinueWith(t =>
        {
            _kokedexArmando = false;
            var (ok, error) = t.Result;
            var abrirAhora = _kokedexAbrir && ok;
            if (ok || _kokedexAbrir) _kokedexAbrir = false;
            if (!ok && aviso != null) Avisar(aviso, T("No se pudo armar la Kokedex: ", "Could not build the Kokedex: ") + error.Split('\n').FirstOrDefault());
            else if (abrirAhora)
            {
                try { Process.Start(new ProcessStartInfo(ArchivoKokedex) { UseShellExecute = true }); } catch { }
                if (aviso != null) Exito(aviso, T("Kokedex abierta en el navegador. Se actualiza sola al guardar: recargala para ver los cambios.",
                    "Kokedex opened in the browser. It updates itself when you save: reload it to see the changes."));
            }

            if (_kokedexOtraVez) { _kokedexOtraVez = false; ArmarKokedex(false, aviso); }
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }
}
