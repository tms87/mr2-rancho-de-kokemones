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
    private Label _tituloArchivo = null!;
    private TextBox _carpetaExportados = null!;
    private List<Rival> _exportados = [], _boveda = [];

    private static string CarpetaExportadosPorDefecto() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"MR2-Rancho-de-Kokemones\Reloaded-II\User\Mods\MRDX.Custom.Leagues\Exportados");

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
        _gridExportados.Columns.Add(Solo("Exportado", 75));
        _gridExportados.Columns.Add(Solo("Estado", 260));
        der.Controls.Add(_gridExportados);
        var botonesMonstruo = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        botonesMonstruo.Controls.Add(Boton(T("Guardar los marcados en la bóveda ↓", "Save the checked ones in the vault ↓"), GuardarEnBoveda));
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
        _gridBoveda.Columns.Add(Solo("Exportado", 75));
        _gridBoveda.Columns.Add(new DataGridViewComboBoxColumn { Name = "Liga", HeaderText = T("Liga", "League"), DataSource = Datos.Rangos, Width = 55 });
        _gridBoveda.Columns.Add(Solo("Estado", 300));
        _gridBoveda.Columns.Add(Solo("Origen", 260));
        tabla.Controls.Add(_gridBoveda);

        var abajo = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        abajo.Controls.Add(Boton(T("Agregar los marcados a la lista de rivales", "Add the checked ones to the rivals list"), AgregarRivales));
        abajo.Controls.Add(Boton(T("Quitar de la bóveda", "Remove from the vault"), QuitarDeBoveda));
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
        if (_listaArchivos.SelectedItem is not ArchivoExportado a)
        {
            _tituloArchivo.Text = T("Monstruos: (no hay archivos de exportados en la carpeta)", "Monsters: (no export files in the folder)");
            return;
        }

        _tituloArchivo.Text = T($"Monstruos de {a.Nombre}:", $"Monsters in {a.Nombre}:");
        foreach (var r in _exportados.Where(x => x.Archivo == a.Ruta))
        {
            var guardado = EnBoveda(r);
            var i = _gridExportados.Rows.Add(false, r.Nombre, r.Entrenador, r.Raza, r.Total, r.Liga,
                guardado != null ? T($"Ya está en la bóveda ({Path.GetFileName(guardado.Archivo)})", $"Already in the vault ({Path.GetFileName(guardado.Archivo)})") : T("Nuevo", "New"));
            _gridExportados.Rows[i].Tag = r;
            if (guardado != null) _gridExportados.Rows[i].DefaultCellStyle.ForeColor = Color.Gray;
        }
    }

    /// <summary>El de la bóveda que es este mismo monstruo (mismos bytes; sin ellos, mismo nombre, raza y stats).</summary>
    private Rival? EnBoveda(Rival r) => _boveda.FirstOrDefault(x => r.Completo
        ? (string?)x.Datos["crudo"] == (string?)r.Datos["crudo"]
        : x.Nombre == r.Nombre && x.Raza == r.Raza && x.Total == r.Total && x.Entrenador == r.Entrenador);

    private void GuardarEnBoveda()
    {
        _gridExportados.EndEdit();
        var guardados = new List<string>();
        var repetidos = new List<string>();
        foreach (DataGridViewRow fila in _gridExportados.Rows)
        {
            if (fila.Tag is not Rival r || fila.Cells["Marcar"].Value is not true) continue;
            if (EnBoveda(r) != null) { repetidos.Add(r.Nombre); continue; }

            CopiarABoveda(r);
            guardados.Add(r.Nombre);
        }

        CargarBoveda();
        MostrarArchivo();
        if (guardados.Count == 0 && repetidos.Count == 0)
        {
            MessageBox.Show(T("Marcá en la columna Guardar los monstruos que querés pasar a la bóveda.", "Check, in the Save column, the monsters you want to put in the vault."), T("Bóveda", "Vault"));
            return;
        }

        MessageBox.Show((guardados.Count > 0 ? T($"Guardados en la bóveda: {string.Join(", ", guardados)}.", $"Saved in the vault: {string.Join(", ", guardados)}.") : T("No se guardó ninguno.", "None was saved."))
                        + (repetidos.Count > 0 ? T($"\n\nYa estaban: {string.Join(", ", repetidos)}.", $"\n\nAlready there: {string.Join(", ", repetidos)}.") : ""), T("Bóveda", "Vault"));
    }

    /// <summary>Guarda una copia del monstruo en la bóveda y la suma a la lista en memoria.</summary>
    private void CopiarABoveda(Rival r)
    {
        var copia = new Rival { Archivo = "", Datos = r.Datos.DeepClone().AsObject() };
        Directory.CreateDirectory(_repo.Boveda);
        // Dos monstruos con el mismo nombre y raza (de distintos jugadores, o el mismo más grande): "Nombre_X-Y 2.json".
        var baseNombre = Path.GetFileNameWithoutExtension(copia.NombreArchivo());
        var destino = Path.Combine(_repo.Boveda, baseNombre + ".json");
        for (var n = 2; File.Exists(destino); n++) destino = Path.Combine(_repo.Boveda, $"{baseNombre} {n}.json");
        copia.Guardar(destino);
        _boveda.Add(Rival.Leer(destino));
    }

    /// <summary>
    ///     Si un rival de jugadores y uno de la bóveda son el mismo monstruo: mismos bytes o, sin ellos, misma raza, stats
    ///     y entrenador (el nombre no cuenta, porque en la lista de rivales se puede cambiar).
    /// </summary>
    private static bool MismoMonstruo(Rival rival, Rival deBoveda) => rival.Completo
        ? (string?)deBoveda.Datos["crudo"] == (string?)rival.Datos["crudo"]
        : deBoveda.Raza == rival.Raza && deBoveda.Total == rival.Total && deBoveda.Entrenador == rival.Entrenador;

    private bool EsRival(Rival deBoveda) => _lista.Any(x => MismoMonstruo(x, deBoveda));

    // ---- Bóveda ----

    private void CargarBoveda()
    {
        _boveda = _repo.LeerRivales(_repo.Boveda);
        // Todos los rivales de jugadores están también en la bóveda: los que faltan (por ejemplo, los agregados antes de
        // que existiera) se copian acá.
        foreach (var r in _lista.Where(r => !_boveda.Any(b => MismoMonstruo(r, b))).ToList()) CopiarABoveda(r);
        _boveda = _boveda.OrderBy(r => r.Nombre).ThenBy(r => Path.GetFileName(r.Archivo)).ToList();
        _gridBoveda.Rows.Clear();
        foreach (var r in _boveda)
        {
            var sugerida = LigaSugerida(r.Total, r.Liga, _rangos);
            var estado = EstadoRival(r, _originales);
            // Siempre desmarcados: se eligen uno por uno.
            var i = _gridBoveda.Rows.Add(false, r.Nombre, VersionEnColumna(_gridBoveda, r.Version), r.Entrenador, r.Raza, r.Total,
                r.Liga, sugerida, estado == "" ? (sugerida != r.Liga ? T($"Disponible (sus stats encajan en {sugerida})", $"Available (its stats fit {sugerida})") : T("Disponible", "Available")) : estado,
                (string?)r.Datos["origen"] ?? "");
            _gridBoveda.Rows[i].Tag = r;
            if (estado != "") _gridBoveda.Rows[i].DefaultCellStyle.ForeColor = Color.Gray;
        }
    }

    private void AgregarRivales()
    {
        _gridBoveda.EndEdit();
        var claves = _lista.Concat(_originales).Select(x => Clave(x.Nombre, x.Version)).ToHashSet();
        var agregados = new List<string>();
        var problemas = new List<string>();
        foreach (DataGridViewRow fila in _gridBoveda.Rows)
        {
            if (fila.Tag is not Rival r || fila.Cells["Marcar"].Value is not true) continue;
            var copia = new Rival { Archivo = "", Datos = r.Datos.DeepClone().AsObject() };
            copia.Version = fila.Cells["Version"].Value as string ?? "";
            copia.Liga = fila.Cells["Liga"].Value as string ?? r.Liga;
            if (!claves.Add(Clave(copia.Nombre, copia.Version)))
            {
                problemas.Add(T($"{copia.Etiqueta}: ya hay un rival con ese nombre y versión (elegí otra versión)", $"{copia.Etiqueta}: there is already a rival with that name and version (pick another version)"));
                continue;
            }

            var destino = Path.Combine(_repo.Jugadores, copia.NombreArchivo());
            if (File.Exists(destino)) { problemas.Add(T($"{copia.Etiqueta}: ya existe {Path.GetFileName(destino)}", $"{copia.Etiqueta}: {Path.GetFileName(destino)} already exists")); continue; }
            Directory.CreateDirectory(_repo.Jugadores);
            copia.Guardar(destino);
            agregados.Add(T($"{copia.Etiqueta} (liga {copia.Liga})", $"{copia.Etiqueta} (league {copia.Liga})"));
        }

        CargarRivales();
        MessageBox.Show((agregados.Count > 0 ? T($"Agregados a los rivales: {string.Join(", ", agregados)}. Siguen en la bóveda.", $"Added to the rivals: {string.Join(", ", agregados)}. They stay in the vault.") : T("No se agregó ninguno.", "None was added."))
                        + (problemas.Count > 0 ? T("\n\nNo se agregaron:\n", "\n\nNot added:\n") + string.Join("\n", problemas) : ""), T("Rivales", "Rivals"));
    }

    private void QuitarDeBoveda()
    {
        _gridBoveda.EndEdit();
        var marcados = _gridBoveda.Rows.Cast<DataGridViewRow>().Where(f => f.Cells["Marcar"].Value is true).Select(f => f.Tag).OfType<Rival>().ToList();
        if (marcados.Count == 0 && _gridBoveda.CurrentRow?.Tag is Rival actual) marcados.Add(actual);
        if (marcados.Count == 0) { MessageBox.Show(T("Elegí un monstruo de la bóveda.", "Pick a monster from the vault."), T("Bóveda", "Vault")); return; }

        // Los rivales tienen que estar en la bóveda: para sacarlos, primero se quitan de la lista de rivales.
        var rivales = marcados.Where(EsRival).ToList();
        marcados = marcados.Except(rivales).ToList();
        if (marcados.Count == 0)
        {
            MessageBox.Show(T($"{string.Join(", ", rivales.Select(m => m.Nombre))}: son rivales, y todos los rivales están en la bóveda. Para sacarlos, primero quitalos de la pestaña Rivales.",
                $"{string.Join(", ", rivales.Select(m => m.Nombre))}: they are rivals, and every rival is in the vault. To take them out, first remove them in the Rivals tab."), T("Bóveda", "Vault"));
            return;
        }

        var nombres = string.Join(", ", marcados.Select(m => m.Nombre));
        if (MessageBox.Show(T($"¿Quitar de la bóveda: {nombres}?\n\nLos que ya agregaste a una competencia se quedan ahí.",
                        $"Remove from the vault: {nombres}?\n\nThe ones you already added to a competition stay there.")
                    + (rivales.Count > 0
                        ? T($"\n\nNo se quitan, porque son rivales: {string.Join(", ", rivales.Select(m => m.Nombre))}.",
                            $"\n\nNot removed, because they are rivals: {string.Join(", ", rivales.Select(m => m.Nombre))}.")
                        : ""),
                T("Bóveda", "Vault"), MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        foreach (var m in marcados) File.Delete(m.Archivo);
        CargarBoveda();
        MostrarArchivo();
    }

    /// <summary>Los de la bóveda con el monstruo completo, para elegirlos como participantes de una competencia.</summary>
    private IEnumerable<(MonstruoGuardado Monstruo, string Origen)> MonstruosDeBoveda()
    {
        foreach (var r in _repo.LeerRivales(_repo.Boveda).OrderBy(r => r.Nombre))
        {
            if (r.Datos["crudo"] == null) continue;
            var origen = (string?)r.Datos["origen"] ?? T("bóveda", "vault");
            var m = MonstruoGuardado.DeJson(r.Datos, origen);
            if (m.Crudo.Length == MonstruoGuardado.Tamano) yield return (m, origen);
        }
    }
}
