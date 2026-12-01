using System.Text.Json.Nodes;

namespace EditorKokemon;

/// <summary>
///     Pestaña Bóveda. Los monstruos de los exportados (los de uno mismo o los recibidos de GitHub) se guardan primero
///     en la bóveda de la liga (boveda\, un archivo por monstruo, se sube con el resto del contenido). Desde ahí se
///     suman a la lista de rivales, o se eligen como participantes en la pestaña Competencias.
///
///     Arriba, los archivos de exportados a la izquierda (se abren o se descartan) y los monstruos del elegido a la
///     derecha (se guardan en la bóveda); abajo, la bóveda.
/// </summary>
public sealed partial class Ventana
{
    private DataGridView _gridExportados = null!, _gridBoveda = null!;
    private ListBox _listaArchivos = null!;
    private Label _tituloArchivo = null!, _avisoArchivos = null!, _avisoExportados = null!, _avisoBoveda = null!;
    private TextBox _carpetaExportados = null!;
    private List<Rival> _exportados = [], _boveda = [];

    /// <summary>
    ///     Mis exportados: los del mod Leagues de la instalación del juego. Para desarrollo, un exportados-local.txt en la
    ///     raíz de la liga (no se sube: está en .gitignore) con otra carpeta, por ejemplo la del Reloaded-II de desarrollo.
    /// </summary>
    private string CarpetaExportadosPorDefecto()
    {
        var local = Path.Combine(_repo.Raiz, "exportados-local.txt");
        if (File.Exists(local) && File.ReadAllText(local).Trim() is { Length: > 0 } ruta) return Environment.ExpandEnvironmentVariables(ruta);
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"MR2-Rancho-de-Kokemones\Reloaded-II\User\Mods\MRDX.Custom.Leagues\Exportados");
    }

    private TabPage PestanaBoveda()
    {
        var p = new TabPage(T("Bóveda", "Vault")) { Name = "boveda" };
        var tabla = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
        tabla.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tabla.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
        tabla.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tabla.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        tabla.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var arriba = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
        arriba.Controls.Add(new Label { Text = T("Exportados:", "Exports:"), AutoSize = true, Margin = new Padding(3, 8, 3, 3) });
        _carpetaExportados = new TextBox { Width = 560, Text = HayRecibidos() ? CarpetaRecibidos : CarpetaExportadosPorDefecto() };
        arriba.Controls.Add(_carpetaExportados);
        arriba.Controls.Add(Boton(T("Cambiar…", "Change…"), () =>
        {
            using var d = new FolderBrowserDialog { SelectedPath = _carpetaExportados.Text };
            if (d.ShowDialog() == DialogResult.OK) { _carpetaExportados.Text = d.SelectedPath; CargarExportados(); }
        }));
        arriba.Controls.Add(Boton(T("Recibidos (GitHub)", "Received (GitHub)"), () => { _carpetaExportados.Text = CarpetaRecibidos; CargarExportados(); }));
        arriba.Controls.Add(Boton(T("Mis exportados", "My exports"), () => { _carpetaExportados.Text = CarpetaExportadosPorDefecto(); CargarExportados(); }));
        arriba.Controls.Add(Boton(T("Recargar", "Reload"), CargarRivales));
        tabla.Controls.Add(arriba);

        // ---- Exportados: archivos a la izquierda, sus monstruos a la derecha ----
        var division = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };
        division.HandleCreated += (_, _) => division.SplitterDistance = 320;

        var izq = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        izq.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        izq.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        izq.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        izq.Controls.Add(new Label { Text = T("Archivos:", "Files:"), AutoSize = true, Margin = new Padding(3, 6, 3, 3) });
        _listaArchivos = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true };
        _listaArchivos.SelectedIndexChanged += (_, _) => MostrarArchivo();
        _listaArchivos.DoubleClick += (_, _) => AbrirArchivo();
        izq.Controls.Add(_listaArchivos);
        var botonesArchivo = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        botonesArchivo.Controls.Add(Boton(T("Abrir", "Open"), AbrirArchivo));
        botonesArchivo.Controls.Add(Boton(T("Descartar", "Discard"), DescartarArchivo));
        _avisoArchivos = Aviso(300);
        botonesArchivo.Controls.Add(_avisoArchivos);
        izq.Controls.Add(botonesArchivo);
        division.Panel1.Controls.Add(izq);

        var der = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        der.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        der.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        der.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _tituloArchivo = new Label { Text = T("Monstruos:", "Monsters:"), AutoSize = true, Margin = new Padding(3, 6, 3, 3) };
        der.Controls.Add(_tituloArchivo);
        _gridExportados = Grilla();
        _gridExportados.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Marcar", HeaderText = T("Guardar", "Save"), Width = 60 });
        _gridExportados.Columns.Add(Solo("Nombre", 110));
        _gridExportados.Columns.Add(Solo("Entrenador", 90));
        _gridExportados.Columns.Add(Solo("Raza", 170));
        _gridExportados.Columns.Add(Solo("Total", 60));
        _gridExportados.Columns.Add(Solo("Liga original", 110));
        _gridExportados.Columns.Add(Solo("Estado", 260));
        der.Controls.Add(_gridExportados);
        var botonesMonstruo = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        botonesMonstruo.Controls.Add(Boton(T("Guardar los marcados en la bóveda ↓", "Save the checked ones in the vault ↓"), GuardarEnBoveda));
        _avisoExportados = Aviso();
        botonesMonstruo.Controls.Add(_avisoExportados);
        der.Controls.Add(botonesMonstruo);
        division.Panel2.Controls.Add(der);
        tabla.Controls.Add(division);

        // ---- La bóveda ----
        tabla.Controls.Add(new Label { Text = T("Bóveda de la liga:", "League vault:"), AutoSize = true, Margin = new Padding(3, 8, 3, 3) });
        _gridBoveda = Grilla();
        _gridBoveda.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Marcar", HeaderText = T("Rival", "Rival"), Width = 50 });
        _gridBoveda.Columns.Add(Solo("Nombre", 110));
        _gridBoveda.Columns.Add(ColumnaVersion(_gridBoveda));
        _gridBoveda.Columns.Add(Solo("Entrenador", 90));
        _gridBoveda.Columns.Add(Solo("Raza", 170));
        _gridBoveda.Columns.Add(Solo("Total", 60));
        _gridBoveda.Columns.Add(Solo("Liga original", 110));
        _gridBoveda.Columns.Add(new DataGridViewComboBoxColumn { Name = "Liga", HeaderText = T("Liga", "League"), DataSource = Datos.Rangos, Width = 55 });
        _gridBoveda.Columns.Add(Solo("Estado", 300));
        _gridBoveda.Columns.Add(Solo("Origen", 260));
        _gridBoveda.CellValueChanged += (_, e) => GuardarVersionBoveda(e.RowIndex, e.ColumnIndex);
        tabla.Controls.Add(_gridBoveda);

        var abajo = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        abajo.Controls.Add(Boton(T("Agregar los marcados a la lista de rivales", "Add the checked ones to the rivals list"), AgregarRivales));
        abajo.Controls.Add(Boton(T("Quitar de la bóveda", "Remove from the vault"), QuitarDeBoveda));
        _avisoBoveda = Aviso();
        abajo.Controls.Add(_avisoBoveda);
        abajo.Controls.Add(new Label
        {
            AutoSize = true, Margin = new Padding(12, 8, 3, 3),
            Text = T("Para una competencia, elegí \"Bóveda\" en la pestaña Competencias. Liga: la que alcanzó en el juego; si sus stats no encajan con los originales de esa liga, se propone otra.",
                "For a competition, pick \"Vault\" in the Competitions tab. League: the one it reached in the game; if its stats don't fit that league's originals, another one is suggested.")
        });
        tabla.Controls.Add(abajo);

        p.Controls.Add(tabla);
        return p;
    }

    // ---- Exportados ----

    private void CargarExportados()
    {
        _exportados = _repo.LeerRivales(_carpetaExportados.Text);

        // Recibidos, por número de issue; mis exportados, el más nuevo primero (empiezan con la fecha del juego).
        var elegido = (_listaArchivos.SelectedItem as ArchivoExportado)?.Ruta;
        var archivos = _exportados.GroupBy(r => r.Archivo).Select(g => new ArchivoExportado(g.Key, g.Count()));
        archivos = EsCarpetaRecibidos ? archivos.OrderBy(a => NumeroIssue(a.Ruta)).ThenBy(a => a.Nombre) : archivos.OrderByDescending(a => a.Nombre);
        _listaArchivos.BeginUpdate();
        _listaArchivos.Items.Clear();
        foreach (var a in archivos) _listaArchivos.Items.Add(a);
        _listaArchivos.EndUpdate();

        var indice = _listaArchivos.Items.Cast<ArchivoExportado>().ToList().FindIndex(a => a.Ruta == elegido);
        if (indice < 0 && _listaArchivos.Items.Count > 0) indice = 0;
        _listaArchivos.SelectedIndex = indice;
        if (indice < 0) MostrarArchivo();
    }

    /// <summary>Muestra a la derecha los monstruos del archivo elegido a la izquierda.</summary>
    private void MostrarArchivo()
    {
        _gridExportados.Rows.Clear();
        _avisoExportados.Text = "";
        if (_listaArchivos.SelectedItem is not ArchivoExportado a)
        {
            _tituloArchivo.Text = T("Monstruos: (no hay archivos de exportados en la carpeta)", "Monsters: (no export files in the folder)");
            return;
        }

        _tituloArchivo.Text = T($"Monstruos de {a.Nombre}:", $"Monsters in {a.Nombre}:");
        foreach (var r in _exportados.Where(x => x.Archivo == a.Ruta))
        {
            var guardado = EnBoveda(r);
            var otra = guardado == null ? OtraVersion(r) : null;
            var estado = guardado != null ? T($"Ya está en la bóveda ({Path.GetFileName(guardado.Archivo)})", $"Already in the vault ({Path.GetFileName(guardado.Archivo)})")
                : otra != null ? T($"Otra versión de {otra.Etiqueta}", $"Another version of {otra.Etiqueta}")
                : T("Nuevo", "New");
            var i = _gridExportados.Rows.Add(false, r.Nombre, r.Entrenador, r.Raza, r.Total, r.Liga, estado);
            _gridExportados.Rows[i].Tag = r;
            if (guardado != null) _gridExportados.Rows[i].DefaultCellStyle.ForeColor = Color.Gray;
        }
    }

    /// <summary>¿Es el mismo monstruo (mismos bytes; sin ellos, mismo nombre, raza y stats)?</summary>
    private static bool MismoMonstruo(Rival x, Rival r) => r.Completo
        ? (string?)x.Datos["crudo"] == (string?)r.Datos["crudo"]
        : x.Nombre == r.Nombre && x.Raza == r.Raza && x.Total == r.Total && x.Entrenador == r.Entrenador;

    /// <summary>El año del exportado de donde salió: el metadato "anio" o, en los guardados antes, la fecha del origen.</summary>
    private static int? AnioExportado(Rival r) => (int?)r.Datos["anio"] ?? Torneo.Reglas.AnioDeOrigen((string?)r.Datos["origen"] ?? "");

    /// <summary>El de la bóveda que ya es este monstruo de este exportado: el mismo monstruo, exportado el mismo año.</summary>
    private Rival? EnBoveda(Rival r) => _boveda.FirstOrDefault(x => MismoMonstruo(x, r) && AnioExportado(x) == AnioExportado(r));

    /// <summary>
    ///     El de la bóveda que es este mismo monstruo pero de un exportado de otro año (por ejemplo, congelado en 1005 y
    ///     exportado de nuevo en 1010): se puede guardar como otra versión.
    /// </summary>
    private Rival? OtraVersion(Rival r) => _boveda.FirstOrDefault(x => MismoMonstruo(x, r));

    /// <summary>
    ///     La versión con la que entra a la bóveda: el año del juego que trae el monstruo en el exportado ("anio"), solo el
    ///     número. Los exportados de antes no lo traen: entran sin versión.
    /// </summary>
    private static string VersionAlImportar(Rival r) => (int?)r.Datos["anio"] is { } a ? a.ToString() : "";

    /// <summary>Guarda en el archivo de la bóveda la versión escrita en la grilla.</summary>
    private void GuardarVersionBoveda(int fila, int columna)
    {
        if (fila < 0 || _gridBoveda.Columns[columna].Name != "Version" || _gridBoveda.Rows[fila].Tag is not Rival r) return;
        var version = (_gridBoveda.Rows[fila].Cells[columna].Value as string ?? "").Trim();
        if (version == r.Version) return;
        r.Version = version;
        r.Guardar(r.Archivo);
        Exito(_avisoBoveda, version == "" ? T($"{r.Nombre}: versión borrada.", $"{r.Nombre}: version cleared.")
            : T($"{r.Nombre}: versión \"{version}\" guardada en la bóveda.", $"{r.Nombre}: version \"{version}\" saved in the vault."));
    }

    private void GuardarEnBoveda()
    {
        _gridExportados.EndEdit();
        var guardados = new List<string>();
        var repetidos = new List<string>();
        foreach (DataGridViewRow fila in _gridExportados.Rows)
        {
            if (fila.Tag is not Rival r || fila.Cells["Marcar"].Value is not true) continue;
            if (EnBoveda(r) != null) { repetidos.Add(r.Nombre); continue; }

            // Otra versión de uno que ya está (el mismo monstruo, exportado otro año) se guarda aparte.
            var version = VersionAlImportar(r);
            _boveda.Add(Rival.Leer(_repo.ArchivoBoveda(_repo.GuardarEnBoveda(r.Datos, version))));
            guardados.Add(version == "" ? r.Nombre : $"{r.Nombre} ({version})");
        }

        CargarBoveda();
        MostrarArchivo();
        if (guardados.Count == 0 && repetidos.Count == 0)
        {
            Avisar(_avisoExportados, T("Marcá en la columna Guardar los monstruos que querés pasar a la bóveda.", "Check, in the Save column, the monsters you want to put in the vault."));
            return;
        }

        Avisar(_avisoExportados, guardados.Count > 0 && repetidos.Count == 0, (guardados.Count > 0 ? T($"Guardados en la bóveda: {string.Join(", ", guardados)}.", $"Saved in the vault: {string.Join(", ", guardados)}.") : T("No se guardó ninguno.", "None was saved."))
                                 + (repetidos.Count > 0 ? T($" Ya estaban: {string.Join(", ", repetidos)}.", $" Already there: {string.Join(", ", repetidos)}.") : ""));
    }

    // ---- Bóveda ----

    /// <summary>Dónde se usa cada monstruo de la bóveda (rivales y competencias), por id.</summary>
    private Dictionary<string, List<string>> _usos = [];

    private void CargarBoveda()
    {
        _usos = _repo.Usos();
        _boveda = _repo.LeerRivales(_repo.Boveda).OrderBy(r => r.Nombre).ThenBy(r => Path.GetFileName(r.Archivo)).ToList();
        _gridBoveda.Rows.Clear();
        foreach (var r in _boveda)
        {
            var sugerida = LigaSugerida(r.Total, r.Liga, _rangos);
            var usos = _usos.GetValueOrDefault(Repo.IdDe(r)) ?? [];
            var estado = usos.Count > 0
                ? T($"Usado: {string.Join(", ", usos)}", $"Used: {string.Join(", ", usos)}")
                : sugerida != r.Liga ? T($"Sin usar (sus stats encajan en {sugerida})", $"Unused (its stats fit {sugerida})") : T("Sin usar", "Unused");
            // Siempre desmarcados: se eligen uno por uno.
            var i = _gridBoveda.Rows.Add(false, r.Nombre, VersionEnColumna(_gridBoveda, r.Version), r.Entrenador, r.Raza, r.Total,
                r.Liga, sugerida, estado, (string?)r.Datos["origen"] ?? "");
            _gridBoveda.Rows[i].Tag = r;
            if (usos.Count > 0) _gridBoveda.Rows[i].DefaultCellStyle.ForeColor = Color.Gray;
        }
    }

    /// <summary>Suma a la lista de rivales los marcados: cada rival es una referencia al monstruo de la bóveda.</summary>
    private void AgregarRivales()
    {
        _gridBoveda.EndEdit();
        var claves = _lista.Concat(_originales).Select(x => Clave(x.Nombre, x.Version)).ToHashSet();
        var agregados = new List<string>();
        var problemas = new List<string>();
        foreach (DataGridViewRow fila in _gridBoveda.Rows)
        {
            if (fila.Tag is not Rival r || fila.Cells["Marcar"].Value is not true) continue;
            var version = (fila.Cells["Version"].Value as string ?? "").Trim();
            var liga = fila.Cells["Liga"].Value as string ?? r.Liga;
            // Un original que se había quitado vuelve a la lista (su archivo seguía, con "activo": false).
            if (_originales.FirstOrDefault(o => !o.Activo && o.BovedaId == Repo.IdDe(r)) is { } quitado)
            {
                GuardarRival(quitado, liga, true);
                agregados.Add(T($"{quitado.Etiqueta} (original, liga {liga})", $"{quitado.Etiqueta} (original, league {liga})"));
                continue;
            }

            var rival = new Rival { Archivo = "", Datos = r.Datos.DeepClone().AsObject() };
            rival.Version = version;
            rival.Liga = liga;
            if (!claves.Add(Clave(rival.Nombre, rival.Version)))
            {
                problemas.Add(T($"{rival.Etiqueta}: ya hay un rival con ese nombre y versión (elegí otra versión)", $"{rival.Etiqueta}: there is already a rival with that name and version (pick another version)"));
                continue;
            }

            var destino = Path.Combine(_repo.Jugadores, rival.NombreArchivo());
            if (File.Exists(destino)) { problemas.Add(T($"{rival.Etiqueta}: ya existe {Path.GetFileName(destino)}", $"{rival.Etiqueta}: {Path.GetFileName(destino)} already exists")); continue; }
            Directory.CreateDirectory(_repo.Jugadores);
            new Rival { Archivo = destino, Datos = Repo.Enlace(Repo.IdDe(r), liga, version) }.Guardar(destino);
            agregados.Add(T($"{rival.Etiqueta} (liga {liga})", $"{rival.Etiqueta} (league {liga})"));
        }

        CargarRivales();
        Avisar(_avisoBoveda, agregados.Count > 0 && problemas.Count == 0, (agregados.Count > 0 ? T($"Agregados a los rivales: {string.Join(", ", agregados)}.", $"Added to the rivals: {string.Join(", ", agregados)}.") : T("No se agregó ninguno.", "None was added."))
                             + (problemas.Count > 0 ? T("\nNo se agregaron:\n", "\nNot added:\n") + string.Join("\n", problemas) : ""));
    }

    private void QuitarDeBoveda()
    {
        _gridBoveda.EndEdit();
        var marcados = _gridBoveda.Rows.Cast<DataGridViewRow>().Where(f => f.Cells["Marcar"].Value is true).Select(f => f.Tag).OfType<Rival>().ToList();
        if (marcados.Count == 0 && _gridBoveda.CurrentRow?.Tag is Rival actual) marcados.Add(actual);
        if (marcados.Count == 0) { Avisar(_avisoBoveda, T("Elegí un monstruo de la bóveda.", "Pick a monster from the vault.")); return; }

        // Los rivales y los participantes de las competencias leen sus datos de la bóveda: los que se usan no se quitan.
        _usos = _repo.Usos();
        var usados = marcados.Where(m => _usos.ContainsKey(Repo.IdDe(m))).ToList();
        marcados = marcados.Except(usados).ToList();
        var aviso = usados.Count > 0
            ? T($"No se quitan, porque se usan (primero sacalos de los rivales o de la competencia): {string.Join(", ", usados.Select(m => m.Nombre))}.",
                $"Not removed, because they are in use (first take them out of the rivals or the competition): {string.Join(", ", usados.Select(m => m.Nombre))}.")
            : "";
        if (marcados.Count == 0) { Avisar(_avisoBoveda, aviso); return; }

        var nombres = string.Join(", ", marcados.Select(m => m.Nombre));
        if (MessageBox.Show(T($"¿Quitar de la bóveda: {nombres}?", $"Remove from the vault: {nombres}?") + (aviso != "" ? "\n\n" + aviso : ""),
                T("Bóveda", "Vault"), MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        foreach (var m in marcados) File.Delete(m.Archivo);
        CargarBoveda();
        MostrarArchivo();
        Exito(_avisoBoveda, T($"Quitados de la bóveda: {nombres}.", $"Removed from the vault: {nombres}.") + (aviso != "" ? " " + aviso : ""));
    }

    /// <summary>Los de la bóveda con el monstruo completo, para elegirlos como participantes de una competencia.</summary>
    private IEnumerable<(MonstruoGuardado Monstruo, string Origen)> MonstruosDeBoveda()
    {
        foreach (var r in _repo.LeerRivales(_repo.Boveda).OrderBy(r => r.Nombre))
        {
            if (r.Datos["crudo"] == null) continue;
            var origen = (string?)r.Datos["origen"] ?? T("bóveda", "vault");
            var m = MonstruoGuardado.DeJson(r.Datos, origen, Repo.IdDe(r));
            if (m.Crudo.Length == MonstruoGuardado.Tamano) yield return (m, origen);
        }
    }

    /// <summary>
    ///     Una vez por liga: los rivales y los participantes de las competencias que todavía tienen los datos adentro
    ///     (de antes de la bóveda) pasan a la bóveda y quedan como referencias.
    /// </summary>
    private bool OfrecerMigrar()
    {
        var n = _repo.FueraDeBoveda();
        if (n == 0) return false;
        if (MessageBox.Show(T($"Hay {n} rivales o participantes de competencias que todavía tienen sus datos adentro, de antes de la bóveda.\n\n" +
                              "¿Pasarlos a la bóveda ahora? Cada monstruo queda una sola vez en la bóveda, y los rivales y las competencias pasan a leer sus datos de ahí. " +
                              "Los jugadores necesitan una versión del Rancho con la bóveda.",
                    $"There are {n} rivals or competition participants that still hold their own data, from before the vault.\n\n" +
                    "Move them to the vault now? Each monster ends up once in the vault, and the rivals and competitions read their data from there. " +
                    "Players need a Rancho version with the vault."),
                T("Bóveda", "Vault"), MessageBoxButtons.YesNo) != DialogResult.Yes) return false;
        try
        {
            var (archivos, nuevos) = _repo.MigrarABoveda();
            Exito(_avisoBoveda, T($"Listo: {archivos} archivos pasaron a usar la bóveda y se guardaron {nuevos} monstruos en ella. Revisá los cambios en \"Subir a GitHub\".",
                $"Done: {archivos} files now use the vault and {nuevos} monsters were saved in it. Check the changes in \"Upload to GitHub\"."));
        }
        catch (Exception e)
        {
            Avisar(_avisoBoveda, T("No se pudo pasar todo a la bóveda: ", "Could not move everything to the vault: ") + e.Message);
        }

        return true;
    }
}
