namespace EditorKokemon;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // EditorKokemon --migrar <carpeta de la liga>: pasa todo a la bóveda sin abrir la ventana (para la plantilla).
        if (args.Length == 2 && args[0] == "--migrar")
        {
            var liga = Repo.Buscar(args[1]) ?? throw new DirectoryNotFoundException($"{args[1]} no es una liga (no tiene liga.json)");
            var (archivos, nuevos) = new Repo(liga).MigrarABoveda();
            Console.WriteLine($"{liga}: {archivos} archivos pasaron a usar la bóveda, {nuevos} monstruos nuevos en la bóveda.");
            return;
        }

        ApplicationConfiguration.Initialize();
        // La carpeta del repositorio llega como argumento (Editor Kokemon.bat) o se busca desde el programa.
        var raiz = (args.Length > 0 ? Repo.Buscar(args[0]) : null) ?? Repo.Buscar(AppContext.BaseDirectory);
        // El código del Rancho con el que se compiló (editor.ps1): lo usa la Kokedex de la pestaña Competencias.
        if (args.Length > 1) Ventana.FuenteRancho = args[1];
        if (raiz == null)
        {
            using var d = new FolderBrowserDialog { Description = "Elegí la carpeta del repositorio de tu liga (la que tiene liga.json) / Pick your league repository folder (the one with liga.json)" };
            if (d.ShowDialog() != DialogResult.OK) return;
            raiz = Repo.Buscar(d.SelectedPath);
            if (raiz == null)
            {
                MessageBox.Show("Esa carpeta no es el repositorio de una liga (no tiene liga.json).\nThat folder is not a league repository (no liga.json).", "Editor Kokemon");
                return;
            }
        }

        var repo = new Repo(raiz);
        Textos.Idioma = repo.Idioma;

        Application.Run(new Ventana(repo));
    }
}
