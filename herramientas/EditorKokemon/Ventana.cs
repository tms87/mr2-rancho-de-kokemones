using System.Diagnostics;
using System.Text.Json.Nodes;

namespace EditorKokemon;

/// <summary>Editor de contenido: rivales, torneos, banners y subida a GitHub.</summary>
public sealed partial class Ventana : Form
{
    private readonly Repo _repo;

    public Ventana(Repo repo)
    {
        _repo = repo;
        Text = $"Editor Kokemon — {repo.Raiz}";
        Width = 1180;
        Height = 760;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5f);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(PestanaBoveda());
        tabs.TabPages.Add(PestanaRivales());
        tabs.TabPages.Add(PestanaTorneos());
        tabs.TabPages.Add(PestanaBanners());
        tabs.TabPages.Add(PestanaCompetenciasLiga());
        tabs.TabPages.Add(PestanaCompetencias());
        tabs.TabPages.Add(PestanaSubir());
        tabs.SelectedIndexChanged += (_, _) =>
        {
            if (tabs.SelectedTab?.Name == "subir") ActualizarEstadoGit();
            if (tabs.SelectedTab?.Name == "torneos") RecargarListasTorneo();
        };
        Controls.Add(tabs);
        // Lo que pasó al arrancar (editor.ps1): si la liga se actualizó sola (verde) o por qué no (rojo). Van después
        // de las pestañas para que se acomoden arriba de ellas.
        AvisoDeArranque("EDITOR_KOKEMON_AVISO", Color.DarkRed);
        AvisoDeArranque("EDITOR_KOKEMON_INFO", Color.DarkGreen);
        CargarRivales();
        Shown += (_, _) => { if (OfrecerMigrar()) CargarRivales(); };
    }

    private void AvisoDeArranque(string variable, Color color)
    {
        var lineas = (Environment.GetEnvironmentVariable(variable) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lineas.Length == 0) return;
        Controls.Add(new Label
        {
            Text = string.Join(Environment.NewLine, lineas),
            ForeColor = color,
            Dock = DockStyle.Top,
            AutoSize = false,
            // Alto para el texto entero, cortado al ancho de la ventana (un aviso puede traer el error de git).
            Height = TextRenderer.MeasureText(string.Join(Environment.NewLine, lineas), Font, new Size(ClientSize.Width - 20, 0), TextFormatFlags.WordBreak).Height + 10,
            Padding = new Padding(8, 5, 8, 0)
        });
    }

    // =====================================================================================
    // Rivales
    // =====================================================================================

    // Una lista por liga; en cada una solo se cambia la liga (lo pasa a la lista de esa liga) y se quitan rivales.
    private readonly Dictionary<string, DataGridView> _gridsLiga = [];
    private TabControl _tabsLigas = null!;
    private List<Rival> _lista = [];
    private Label _rAviso = null!;
    private NumericUpDown _depurar = null!;

    // Lugares de cada liga en los torneos del juego (como en Rivales Kokemon): con menos rivales, el juego completa
    // los lugares que faltan con los originales de esos lugares.
    private static readonly Dictionary<string, int> LugaresLiga = new() { ["S"] = 8, ["A"] = 8, ["B"] = 10, ["C"] = 10, ["D"] = 8, ["E"] = 6 };

    private TabPage PestanaRivales()
    {
        var p = new TabPage(T("Rivales", "Rivals")) { Name = "rivales" };
        var tabla = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        tabla.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tabla.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        tabla.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        tabla.Controls.Add(new Label
        {
            Text = T("Rivales que se sortean en los torneos de cada liga. Los originales del juego van en gris. Cambiar la Liga pasa al monstruo a la lista de esa liga. Se suman desde la pestaña Bóveda.",
                "Rivals drawn in each league's tournaments. The game's originals are in gray. Changing the League moves the monster to that league's list. They are added from the Vault tab."),
            AutoSize = true, MaximumSize = new Size(1100, 0), Margin = new Padding(3, 8, 3, 3)
        });

        _tabsLigas = new TabControl { Dock = DockStyle.Fill };
        foreach (var liga in Datos.Rangos)
        {
            var g = Grilla();
            g.MultiSelect = true;
            g.Columns.Add(Solo("Nombre", 110));
            g.Columns.Add(Solo("Versión", 110));
            g.Columns.Add(Solo("Entrenador", 90));
            g.Columns.Add(Solo("Raza", 170));
            g.Columns.Add(Solo("Total", 60));
            g.Columns.Add(Solo("Liga original", 110));
            g.Columns.Add(new DataGridViewComboBoxColumn { Name = "Liga", HeaderText = T("Liga", "League"), DataSource = Datos.Rangos, Width = 55 });
            g.Columns.Add(Solo("Origen", 70));
            g.Columns.Add(Solo("Archivo", 300));
            // El desplegable guarda apenas se elige otra liga (sin esperar a salir de la celda).
            g.CurrentCellDirtyStateChanged += (_, _) => { if (g.IsCurrentCellDirty) g.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            g.CellValueChanged += (_, e) =>
            {
                if (e.RowIndex < 0 || g.Columns[e.ColumnIndex].Name != "Liga" || g.Rows[e.RowIndex].Tag is not Rival r) return;
                var nueva = g.Rows[e.RowIndex].Cells[e.ColumnIndex].Value as string ?? r.Liga;
                if (nueva != r.Liga) BeginInvoke(() => CambiarLiga(r, nueva));
            };
            g.DataError += (_, e) => e.ThrowException = false;
            _gridsLiga[liga] = g;
            var tab = new TabPage(liga) { Name = liga };
            tab.Controls.Add(g);
            _tabsLigas.TabPages.Add(tab);
        }

        tabla.Controls.Add(_tabsLigas);

        var abajo = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        abajo.Controls.Add(Boton(T("Quitar los seleccionados", "Remove the selected ones"), QuitarRivales));
        abajo.Controls.Add(Boton(T("Depurar", "Trim"), DepurarRivales));
        _depurar = new NumericUpDown { Minimum = 0, Maximum = 999, Width = 60, Value = Math.Clamp(_repo.DepurarRivales, 0, 999), Margin = new Padding(3, 6, 3, 3) };
        // El valor es de la liga: se guarda en liga.json apenas se cambia.
        _depurar.ValueChanged += (_, _) =>
        {
            try { _repo.DepurarRivales = (int)_depurar.Value; }
            catch (Exception e) { Avisar(_rAviso, T($"No se pudo guardar el valor en liga.json: {e.Message}", $"Couldn't save the value to liga.json: {e.Message}")); }
        };
        abajo.Controls.Add(_depurar);
        _rAviso = Aviso();
        abajo.Controls.Add(_rAviso);
        tabla.Controls.Add(abajo);

        p.Controls.Add(tabla);
        return p;
    }

    /// <summary>Recarga rivales, bóveda y exportados (lo que dice cada uno depende de los otros).</summary>
    private void CargarRivales()
    {
        _lista = _repo.LeerRivales(_repo.Jugadores);
        _originales = _repo.LeerRivales(_repo.Originales);
        _rangos = _repo.RangosOriginales();

        _rAviso.Text = "";
        var activos = _lista.Concat(_originales).Where(r => r.Activo).ToList();
        foreach (var liga in Datos.Rangos)
        {
            var g = _gridsLiga[liga];
            g.Rows.Clear();
            // Primero los de jugadores, después los originales; cada grupo, del más fuerte al más débil.
            var deLiga = activos.Where(r => (Datos.Rangos.Contains(r.Liga) ? r.Liga : "E") == liga)
                .OrderBy(EsOriginal).ThenByDescending(r => r.Total).ToList();
            foreach (var r in deLiga)
            {
                var original = EsOriginal(r);
                var i = g.Rows.Add(r.Nombre, r.Version, r.Entrenador, r.Raza, r.Total, r.LigaOriginal, liga,
                    original ? T("original", "original") : r.Origen, Path.GetFileName(r.Archivo));
                g.Rows[i].Tag = r;
                if (original) g.Rows[i].DefaultCellStyle.ForeColor = Color.DimGray;
            }

            var falta = LugaresLiga[liga] - deLiga.Count;
            _tabsLigas.TabPages[liga]!.Text = falta > 0 ? $"{liga} ({deLiga.Count}) ⚠" : $"{liga} ({deLiga.Count})";
            _tabsLigas.TabPages[liga]!.ToolTipText = falta > 0
                ? T($"Tiene {deLiga.Count} rivales para {LugaresLiga[liga]} lugares: el juego completa los {falta} que faltan con sus originales.",
                    $"It has {deLiga.Count} rivals for {LugaresLiga[liga]} places: the game fills the missing {falta} with its originals.")
                : "";
        }

        _tabsLigas.ShowToolTips = true;
        CargarBoveda();
        CargarExportados();
    }

    private bool EsOriginal(Rival r) => r.Archivo.StartsWith(_repo.Originales, StringComparison.OrdinalIgnoreCase);

    /// <summary>Le cambia la liga a un rival y lo pasa a la lista de esa liga.</summary>
    private void CambiarLiga(Rival r, string liga)
    {
        try
        {
            GuardarRival(r, liga, r.Activo);
            CargarRivales();
            Exito(_rAviso, T($"{r.Etiqueta} pasó a la liga {liga}.", $"{r.Etiqueta} moved to league {liga}."));
        }
        catch (Exception e)
        {
            CargarRivales();
            Avisar(_rAviso, T($"No se pudo cambiar la liga de {r.Etiqueta}: {e.Message}", $"Couldn't change {r.Etiqueta}'s league: {e.Message}"));
        }
    }

    /// <summary>Escribe el archivo del rival con esa liga y ese estado, sin tocar lo demás.</summary>
    private static void GuardarRival(Rival r, string liga, bool activo)
    {
        // En una referencia a la bóveda se cambia solo la referencia; el monstruo de la bóveda no se toca.
        var o = (r.Enlace ?? r.Datos).DeepClone().AsObject();
        o["liga"] = liga;
        if (activo) o.Remove("activo");
        else o["activo"] = false;
        new Rival { Archivo = r.Archivo, Datos = o }.Guardar(r.Archivo);
    }

    // ---- Versión: desplegable con valores fijos, pero se puede escribir otra ----

    private DataGridViewComboBoxColumn ColumnaVersion(DataGridView grilla)
    {
        var col = new DataGridViewComboBoxColumn
        {
            Name = "Version", HeaderText = T("Versión", "Version"), Width = 110, FlatStyle = FlatStyle.Flat,
            DisplayStyle = DataGridViewComboBoxDisplayStyle.ComboBox
        };
        col.Items.AddRange(Datos.Versiones.Cast<object>().ToArray());
        grilla.EditingControlShowing += (_, e) =>
        {
            if (grilla.CurrentCell?.OwningColumn == col && e.Control is ComboBox cb) cb.DropDownStyle = ComboBoxStyle.DropDown;
        };
        grilla.CellValidating += (_, e) =>
        {
            if (grilla.Columns[e.ColumnIndex] != col) return;
            var texto = (e.FormattedValue as string ?? "").Trim();
            if (!col.Items.Contains(texto)) col.Items.Add(texto);
            grilla.Rows[e.RowIndex].Cells[e.ColumnIndex].Value = texto;
        };
        grilla.DataError += (_, e) => e.ThrowException = false;
        return col;
    }

    /// <summary>Una versión escrita a mano tiene que estar entre las opciones de la columna para poder mostrarse.</summary>
    private static string VersionEnColumna(DataGridView grilla, string version)
    {
        if (grilla.Columns["Version"] is DataGridViewComboBoxColumn col && !col.Items.Contains(version)) col.Items.Add(version);
        return version;
    }

    /// <summary>La liga alcanzada si sus stats encajan con los originales de esa liga; si no, la que encaja.</summary>
    private static string LigaSugerida(int total, string liga, Dictionary<string, (int Min, int Max)> rangos)
    {
        if (rangos.TryGetValue(liga, out var r) && total >= r.Min && total <= r.Max) return liga;
        foreach (var l in Datos.Rangos) // de S a E: la más alta cuyo mínimo alcanza
            if (rangos.TryGetValue(l, out var x) && total >= x.Min) return l;
        return "E";
    }

    private static string Clave(string nombre, string version) => $"{nombre.Trim()}|{version.Trim()}".ToLowerInvariant();

    /// <summary>Vacío si se puede agregar; si no, por qué no (ya está, nombre + versión repetidos).</summary>
    private string EstadoRival(Rival r, List<Rival> originales)
    {
        // El mismo monstruo exacto (mismos bytes) ya está, con cualquier versión.
        var igual = r.Completo ? _lista.FirstOrDefault(x => (string?)x.Datos["crudo"] == (string?)r.Datos["crudo"]) : null;
        if (igual != null) return T($"Ya está en la lista como {igual.Etiqueta}", $"Already in the list as {igual.Etiqueta}");
        if (_lista.Any(x => string.Equals(Path.GetFileName(x.Archivo), r.NombreArchivo(), StringComparison.OrdinalIgnoreCase)
                            && x.Total == r.Total)) return T("Ya está en la lista", "Already in the list");
        if (_lista.Concat(originales).Any(x => Clave(x.Nombre, x.Version) == Clave(r.Nombre, r.Version)))
            return T("Ya hay un rival con ese nombre y versión: elegí otra versión para agregarlo", "There is already a rival with that name and version: pick another version to add it");
        return "";
    }

    /// <summary>Quita esos rivales (ver <see cref="QuitarRivales" />); devuelve los que no se pudieron quitar y por qué.</summary>
    private List<string> Quitar(IEnumerable<Rival> rivales)
    {
        var problemas = new List<string>();
        foreach (var r in rivales)
            try
            {
                if (EsOriginal(r)) GuardarRival(r, r.Liga, false);
                else File.Delete(r.Archivo);
            }
            catch (Exception e)
            {
                problemas.Add($"{r.Etiqueta}: {e.Message}");
            }

        return problemas;
    }

    /// <summary>
    ///     Deja cada liga con a lo sumo el valor de depurado: en las que tienen más rivales, quita los de menor suma de
    ///     stats hasta llegar a ese valor.
    /// </summary>
    private void DepurarRivales()
    {
        var maximo = (int)_depurar.Value;
        var activos = _repo.LeerRivales(_repo.Jugadores).Concat(_repo.LeerRivales(_repo.Originales)).Where(r => r.Activo).ToList();
        var sobran = Datos.Rangos
            .SelectMany(liga => activos.Where(r => (Datos.Rangos.Contains(r.Liga) ? r.Liga : "E") == liga)
                .OrderBy(r => r.Total).ThenBy(r => r.Nombre)
                .ToList() is var deLiga && deLiga.Count > maximo ? deLiga.Take(deLiga.Count - maximo) : [])
            .ToList();
        if (sobran.Count == 0) { Exito(_rAviso, T($"Ninguna liga tiene más de {maximo} rivales: no se quita nada.", $"No league has more than {maximo} rivals: nothing is removed.")); return; }

        string Detalle(IEnumerable<Rival> rs) => string.Join("; ", rs.GroupBy(r => Datos.Rangos.Contains(r.Liga) ? r.Liga : "E")
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(r => $"{r.Etiqueta} ({r.Total})"))}"));
        var detalle = Detalle(sobran);
        if (!Confirmar("depurar " + maximo + " " + string.Join("|", sobran.Select(r => r.Archivo)),
                T($"Depurar a {maximo} por liga quita {sobran.Count}: {detalle}.", $"Trimming to {maximo} per league removes {sobran.Count}: {detalle}."), _rAviso)) return;

        var problemas = Quitar(sobran);
        CargarRivales();
        Avisar(_rAviso, problemas.Count == 0,
            T($"Depurado a {maximo} por liga. Quitados: {detalle}. Siguen en la bóveda.", $"Trimmed to {maximo} per league. Removed: {detalle}. They stay in the vault.")
            + (problemas.Count > 0 ? T("\nNo se pudo con:\n", "\nFailed for:\n") + string.Join("\n", problemas) : ""));
    }

    /// <summary>
    ///     Quita de los rivales los seleccionados de la liga que se ve. Los de jugadores se borran de la lista (siguen en la
    ///     bóveda); los originales quedan con "activo": false, así el sorteo no los usa y se pueden volver a sumar desde la
    ///     bóveda (si se borrara el archivo, Rivales Kokemon los volvería a crear).
    /// </summary>
    private void QuitarRivales()
    {
        var g = _gridsLiga[_tabsLigas.SelectedTab?.Name ?? "S"];
        var elegidos = g.SelectedRows.Cast<DataGridViewRow>().Select(f => f.Tag).OfType<Rival>().ToList();
        if (elegidos.Count == 0) { Avisar(_rAviso, T("Elegí uno o más rivales de la lista.", "Pick one or more rivals from the list.")); return; }
        var nombres = string.Join(", ", elegidos.Select(r => r.Etiqueta));
        var clave = "quitar rivales " + string.Join("|", elegidos.Select(r => r.Archivo).Order());
        if (!Confirmar(clave, T($"¿Quitar de los rivales: {nombres}?", $"Remove from the rivals: {nombres}?"), _rAviso)) return;

        var problemas = Quitar(elegidos);
        CargarRivales();
        Avisar(_rAviso, problemas.Count == 0,
            T($"Quitados de los rivales: {nombres}. Siguen en la bóveda, desde donde se pueden volver a sumar.",
                $"Removed from the rivals: {nombres}. They stay in the vault, where they can be added again.")
            + (problemas.Count > 0 ? T("\nNo se pudo con:\n", "\nFailed for:\n") + string.Join("\n", problemas) : ""));
    }

    // =====================================================================================
    // Torneos
    // =====================================================================================

    private ArchivoTorneos _torneos = null!;
    private ListBox _listaTorneos = null!;
    private TextBox _tNombre = null!, _tGrupos = null!;
    private ComboBox _tRango = null!, _tPlantilla = null!, _tModoPart = null!, _tModoBonus = null!, _tItem = null!, _tBanner = null!;
    private NumericUpDown[] _tPremios = null!;
    private RadioButton _tSorteo = null!, _tFecha = null!;
    private NumericUpDown _tMes = null!, _tSemana = null!, _tEntre = null!;
    private ListBox _tCustom = null!;
    private Button _tAgregarRivales = null!, _tQuitarRivales = null!;
    private Form? _tVentanaRivales;
    private int _tTorneoMostrado = -1; // el selector de rivales se cierra solo si se pasa a otro torneo
    private JsonNode? _tHuecosOriginales; // huecos aleatorios que traía el torneo (se conservan si sigue en "Aleatorio")
    private Label _tAviso = null!;

    private TabPage PestanaTorneos()
    {
        var p = new TabPage(T("Torneos", "Tournaments")) { Name = "torneos" };
        // La lista queda de ancho fijo y el formulario crece con la ventana (SplitterDistance se pone cuando el control
        // ya tiene tamaño; antes no se aplicaba y la lista ocupaba casi todo).
        var split = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };
        split.HandleCreated += (_, _) => split.SplitterDistance = 330;

        var izq = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 };
        izq.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        izq.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _listaTorneos = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
        _listaTorneos.SelectedIndexChanged += (_, _) => MostrarTorneo();
        izq.Controls.Add(_listaTorneos);
        var bIzq = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        bIzq.Controls.Add(Boton(T("Nuevo", "New"), () => AgregarTorneo(false)));
        bIzq.Controls.Add(Boton(T("Duplicar", "Duplicate"), () => AgregarTorneo(true)));
        bIzq.Controls.Add(Boton(T("Borrar", "Delete"), BorrarTorneo));
        izq.Controls.Add(bIzq);
        split.Panel1.Controls.Add(izq);

        var f = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoScroll = true, Padding = new Padding(8) };
        f.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        f.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        _tNombre = new TextBox { Width = 320 };
        Fila(f, T("Nombre", "Name"), _tNombre);

        _tRango = Combo(Datos.Rangos);
        _tPlantilla = Combo([]);
        _tPlantilla.Width = 520;
        _tRango.SelectedIndexChanged += (_, _) =>
        {
            _tPlantilla.Items.Clear();
            foreach (var pl in Datos.Plantillas.Where(x => x.Rango == (string?)_tRango.SelectedItem)) _tPlantilla.Items.Add(pl);
            if (_tPlantilla.Items.Count > 0) _tPlantilla.SelectedIndex = 0;
            CerrarSelectorRivales();
        };
        Fila(f, T("Rango", "Rank"), _tRango);
        Fila(f, T("Copia de", "Copy of"), _tPlantilla, T("Formato, estadio, música, trofeo y (si no los cambiás) premio y bonus.", "Format, stadium, music, trophy and (unless you change them) prize and bonus."));

        _tModoPart = Combo([T("Aleatorio", "Random"), T("Entre los X mejores", "Among the X best"), T("Entre los X peores", "Among the X worst"),
            T("Custom Rivales", "Custom rivals")]);
        _tModoPart.Width = 320;
        _tModoPart.SelectedIndexChanged += (_, _) => ActualizarModoParticipantes();
        Fila(f, T("Participantes", "Participants"), _tModoPart);

        _tEntre = new NumericUpDown { Minimum = 1, Maximum = 999, Width = 60, Value = 10 };
        var entre = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        entre.Controls.Add(new Label { Text = "X =", AutoSize = true, Margin = new Padding(3, 6, 3, 0) });
        entre.Controls.Add(_tEntre);
        Fila(f, "", entre, T("Aleatorio: cualquier monstruo del rango (el sorteo semanal de su liga). Entre los X mejores / peores: cada semana se " +
                             "sortean entre los X de más (o menos) stats totales del rango, tantos como tenga el torneo que copia. Custom Rivales: los monstruos de la lista.",
            "Random: any monster of the rank (its league's weekly draw). Among the X best / worst: each week they are drawn among the X with the highest " +
            "(or lowest) stat total of the rank, as many as the copied tournament has. Custom rivals: the monsters on the list."));

        _tCustom = new ListBox { Width = 320, Height = 110, IntegralHeight = false, SelectionMode = SelectionMode.MultiExtended };
        var custom = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        custom.Controls.Add(_tCustom);
        var bCustom = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown };
        _tAgregarRivales = Boton(T("Agregar monstruos…", "Add monsters…"), AbrirSelectorRivales);
        _tQuitarRivales = Boton(T("Quitar", "Remove"), () =>
        {
            foreach (var x in _tCustom.SelectedItems.Cast<object>().ToList()) _tCustom.Items.Remove(x);
        });
        bCustom.Controls.Add(_tAgregarRivales);
        bCustom.Controls.Add(_tQuitarRivales);
        custom.Controls.Add(bCustom);
        Fila(f, "", custom, T("De 1 a 7 rivales de la lista de rivales del rango del torneo.", "1 to 7 rivals from the rivals list of the tournament's rank."));

        var premios = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        _tPremios = Enumerable.Range(0, 4).Select(_ => new NumericUpDown { Maximum = 65000, Increment = 50, Width = 80 }).ToArray();
        foreach (var (n, k) in _tPremios.Select((n, k) => (n, k)))
        {
            premios.Controls.Add(new Label { Text = $"{k + 1}º", AutoSize = true, Margin = new Padding(6, 6, 2, 0) });
            premios.Controls.Add(n);
        }
        premios.Controls.Add(Boton(T("Los de la plantilla", "The template's"), () => { foreach (var n in _tPremios) n.Value = 0; }));
        Fila(f, T("Premios (G)", "Prizes (G)"), premios, T("En 0 = los de la plantilla.", "0 = the template's."));

        _tModoBonus = Combo([T("El de la plantilla", "The template's"), T("Un ítem", "One item"), T("Al azar: grupos de ítems", "Random: item groups")]);
        _tModoBonus.SelectedIndexChanged += (_, _) =>
        {
            _tItem.Enabled = _tModoBonus.SelectedIndex == 1;
            _tGrupos.Enabled = _tModoBonus.SelectedIndex == 2;
        };
        Fila(f, T("Bonus", "Bonus"), _tModoBonus);
        _tItem = Combo(Datos.Items.OrderBy(x => x).ToArray());
        _tItem.Width = 220;
        Fila(f, "", _tItem);
        _tGrupos = new TextBox { Multiline = true, Width = 520, Height = 70, ScrollBars = ScrollBars.Vertical };
        var gruposPanel = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown };
        gruposPanel.Controls.Add(_tGrupos);
        gruposPanel.Controls.Add(Boton(T("Agregar un grupo con los 38 Disc Chips", "Add a group with the 38 Disc Chips"), () =>
        {
            _tModoBonus.SelectedIndex = 2;
            _tGrupos.AppendText((_tGrupos.Text.Length > 0 && !_tGrupos.Text.EndsWith('\n') ? Environment.NewLine : "") + string.Join(", ", Datos.DiscChips));
        }));
        Fila(f, "", gruposPanel, T("Una línea por grupo, ítems separados por coma. Primero sale un grupo y después un ítem del grupo.", "One line per group, items comma separated. First a group is drawn, then an item from it."));

        var cuando = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        _tSorteo = new RadioButton { Text = T("Sorteo anual de su rango", "Yearly draw of its rank"), AutoSize = true, Checked = true };
        _tFecha = new RadioButton { Text = T("Fecha fija:", "Fixed date:"), AutoSize = true };
        _tMes = new NumericUpDown { Minimum = 1, Maximum = 12, Width = 50, Value = 12 };
        _tSemana = new NumericUpDown { Minimum = 1, Maximum = 4, Width = 50, Value = 2 };
        cuando.Controls.AddRange([_tSorteo, _tFecha, new Label { Text = "mes", AutoSize = true, Margin = new Padding(3, 6, 0, 0) }, _tMes,
            new Label { Text = "semana", AutoSize = true, Margin = new Padding(3, 6, 0, 0) }, _tSemana]);
        Fila(f, T("Cuándo", "When"), cuando);

        _tBanner = Combo([]);
        _tBanner.Width = 320;
        Fila(f, "Banner", _tBanner, T("Las imágenes se cargan en la pestaña Banners.", "Images are loaded in the Banners tab."));

        var botones = new FlowLayoutPanel { AutoSize = true };
        botones.Controls.Add(Boton(T("Aplicar cambios a este torneo", "Apply changes to this tournament"), AplicarTorneo));
        botones.Controls.Add(Boton(T("Guardar torneos.json", "Save torneos.json"), GuardarTorneos));
        Fila(f, "", botones);
        _tAviso = new Label { AutoSize = true, ForeColor = Color.DarkRed, MaximumSize = new Size(700, 0) };
        Fila(f, "", _tAviso);

        split.Panel2.Controls.Add(f);
        p.Controls.Add(split);
        CargarTorneos();
        return p;
    }

    private void CargarTorneos()
    {
        CerrarSelectorRivales();
        _torneos = ArchivoTorneos.Leer(_repo.Torneos);
        RecargarListasTorneo();
        ListarTorneos();
    }

    private void RecargarListasTorneo()
    {
        var actual = _tBanner.SelectedItem as string;
        _tBanner.Items.Clear();
        _tBanner.Items.Add("(el de la plantilla)");
        if (Directory.Exists(_repo.Imagenes))
            foreach (var f in Directory.GetFiles(_repo.Imagenes, "*.png").OrderBy(x => x)) _tBanner.Items.Add("imagenes/" + Path.GetFileName(f));
        _tBanner.SelectedItem = actual ?? "(el de la plantilla)";
        if (_tBanner.SelectedIndex < 0) _tBanner.SelectedIndex = 0;
    }

    private void ActualizarModoParticipantes()
    {
        _tEntre.Enabled = _tModoPart.SelectedIndex is 1 or 2;
        _tCustom.Enabled = _tAgregarRivales.Enabled = _tQuitarRivales.Enabled = _tModoPart.SelectedIndex == 3;
        if (_tModoPart.SelectedIndex != 3) CerrarSelectorRivales();
    }

    private List<Rival> RivalesDelRango(string rango) =>
        _repo.LeerRivales(_repo.Originales).Concat(_repo.LeerRivales(_repo.Jugadores))
            .Where(x => x.Activo && x.Liga == rango).OrderByDescending(x => x.Total).ThenBy(x => x.Nombre).ToList();

    private void CerrarSelectorRivales()
    {
        var v = _tVentanaRivales;
        _tVentanaRivales = null;
        v?.Close();
    }

    /// <summary>
    ///     Ventana para elegir monstruos de la lista de rivales del rango del torneo (pedido de Tomas). No bloquea el
    ///     editor; se cierra sola si cambia el torneo, el rango o el modo.
    /// </summary>
    private void AbrirSelectorRivales()
    {
        if (_tVentanaRivales != null) { _tVentanaRivales.Activate(); return; }
        var rango = _tRango.SelectedItem as string ?? "";
        var yaEstan = _tCustom.Items.Cast<object>().Select(x => x.ToString()!.ToLowerInvariant()).ToHashSet();
        var rivales = RivalesDelRango(rango);

        var v = new Form
        {
            Text = T($"Agregar monstruos — rivales del rango {rango}", $"Add monsters — rivals of rank {rango}"), Width = 760, Height = 520,
            StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, MinimizeBox = false
        };
        v.Location = new Point(Left + Math.Max(0, (Width - v.Width) / 2), Top + Math.Max(0, (Height - v.Height) / 2));
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(6) };
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(720, 0), Margin = new Padding(3, 4, 3, 6),
            Text = T("Marcá los monstruos (Ctrl o Shift para varios) y tocá \"Agregar los seleccionados\", o doble clic en uno. Los que ya están en el torneo van en gris.",
                "Select the monsters (Ctrl or Shift for several) and press \"Add the selected ones\", or double-click one. The ones already in the tournament are gray.")
        });
        var g = Grilla();
        g.MultiSelect = true;
        g.Columns.Add(Solo("Nombre", 110));
        g.Columns.Add(Solo("Versión", 110));
        g.Columns.Add(Solo("Entrenador", 90));
        g.Columns.Add(Solo("Raza", 170));
        g.Columns.Add(Solo("Total", 60));
        g.Columns.Add(Solo("Liga original", 110));
        foreach (var r in rivales)
        {
            var i = g.Rows.Add(r.Nombre, r.Version, r.Entrenador, r.Raza, r.Total, r.LigaOriginal);
            g.Rows[i].Tag = r;
            if (yaEstan.Contains(r.Referencia.ToLowerInvariant())) g.Rows[i].DefaultCellStyle.ForeColor = Color.Gray;
        }

        t.Controls.Add(g);
        var abajo = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        var aviso = Aviso(480);
        void Agregar(IEnumerable<Rival> elegidos)
        {
            var nuevos = 0;
            foreach (var r in elegidos)
            {
                if (_tCustom.Items.Cast<object>().Any(x => string.Equals(x.ToString(), r.Referencia, StringComparison.OrdinalIgnoreCase))) continue;
                _tCustom.Items.Add(r.Referencia);
                nuevos++;
                foreach (DataGridViewRow row in g.Rows)
                    if (row.Tag == r) row.DefaultCellStyle.ForeColor = Color.Gray;
            }

            var total = _tCustom.Items.Count;
            if (total > 7) Avisar(aviso, T($"Agregados {nuevos}. Ojo: el torneo tiene {total} y el máximo es 7.", $"Added {nuevos}. Careful: the tournament has {total} and the max is 7."));
            else Exito(aviso, T($"Agregados {nuevos} ({total} en el torneo). Falta \"Aplicar cambios a este torneo\".", $"Added {nuevos} ({total} in the tournament). \"Apply changes to this tournament\" is still needed."));
        }

        g.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0 && g.Rows[e.RowIndex].Tag is Rival r) Agregar([r]); };
        abajo.Controls.Add(Boton(T("Agregar los seleccionados", "Add the selected ones"), () =>
            Agregar(g.SelectedRows.Cast<DataGridViewRow>().OrderBy(x => x.Index).Select(x => x.Tag).OfType<Rival>())));
        abajo.Controls.Add(Boton(T("Cerrar", "Close"), () => v.Close()));
        if (rivales.Count == 0) Avisar(aviso, T($"El rango {rango} no tiene rivales activos.", $"Rank {rango} has no active rivals."));
        abajo.Controls.Add(aviso);
        t.Controls.Add(abajo);
        v.Controls.Add(t);
        v.FormClosed += (_, _) => { if (_tVentanaRivales == v) _tVentanaRivales = null; };
        _tVentanaRivales = v;
        v.Show(this);
    }

    private void ListarTorneos()
    {
        var sel = _listaTorneos.SelectedIndex;
        _listaTorneos.Items.Clear();
        foreach (var t in _torneos.Torneos.OfType<JsonObject>())
        {
            var pl = Datos.Plantillas.FirstOrDefault(x => x.Id == (int?)t["plantilla"]);
            var cuando = t["fecha"] is JsonObject fe ? $"{fe["mes"]}/{fe["semana"]}" : t["id"] != null ? "fijo" : "sorteo";
            _listaTorneos.Items.Add($"[{pl?.Rango ?? "?"}] {(string?)t["nombre"]} — {cuando}");
        }

        if (_listaTorneos.Items.Count > 0) _listaTorneos.SelectedIndex = Math.Clamp(sel, 0, _listaTorneos.Items.Count - 1);
    }

    private JsonObject? TorneoActual() =>
        _listaTorneos.SelectedIndex >= 0 ? _torneos.Torneos[_listaTorneos.SelectedIndex] as JsonObject : null;

    private void MostrarTorneo()
    {
        var t = TorneoActual();
        _tAviso.Text = "";
        if (t == null) return; // también pasa mientras se rearma la lista (al aplicar): no cierra el selector
        if (_listaTorneos.SelectedIndex != _tTorneoMostrado) CerrarSelectorRivales();
        _tTorneoMostrado = _listaTorneos.SelectedIndex;
        _tNombre.Text = (string?)t["nombre"] ?? "";
        var pl = Datos.Plantillas.FirstOrDefault(x => x.Id == (int?)t["plantilla"]);
        _tRango.SelectedItem = pl?.Rango ?? "A";
        if (pl != null) _tPlantilla.SelectedItem = _tPlantilla.Items.Cast<Plantilla>().FirstOrDefault(x => x.Id == pl.Id);
        else _tAviso.Text = T($"La plantilla {t["plantilla"]} no está en la lista del editor (torneo especial): no la cambies.", $"Template {t["plantilla"]} is not in the editor's list (special tournament): don't change it.");

        _tCustom.Items.Clear();
        _tEntre.Value = 10;
        _tHuecosOriginales = null;
        switch (t["participantes"])
        {
            case JsonObject o when o["mejores"] is JsonValue m && m.TryGetValue<int>(out var x):
                _tModoPart.SelectedIndex = 1; _tEntre.Value = Math.Clamp(x, 1, 999); break;
            case JsonObject o when o["peores"] is JsonValue m && m.TryGetValue<int>(out var x):
                _tModoPart.SelectedIndex = 2; _tEntre.Value = Math.Clamp(x, 1, 999); break;
            case JsonValue v when ((string?)v)?.Trim().ToLowerInvariant() == "mejores":
                _tModoPart.SelectedIndex = 1;
                _tAviso.Text = T("Este torneo usa \"mejores\" (los más fuertes del rango, formato viejo). Si aplicás cambios pasa a \"Entre los X mejores\".",
                    "This tournament uses \"mejores\" (the strongest of the rank, old format). Applying changes turns it into \"Among the X best\".");
                break;
            case JsonArray a when a.All(x => x is JsonValue xv && xv.TryGetValue<int>(out _)):
                _tModoPart.SelectedIndex = 0; _tHuecosOriginales = a.DeepClone(); break;
            case JsonArray a:
                _tModoPart.SelectedIndex = 3;
                foreach (var x in a) _tCustom.Items.Add(x?.ToString() ?? "");
                break;
            default:
                _tModoPart.SelectedIndex = 0; break;
        }

        ActualizarModoParticipantes();

        var pr = t["premios"] as JsonArray;
        for (var k = 0; k < 4; k++) _tPremios[k].Value = pr != null && k < pr.Count ? (int)pr[k]! : 0;

        _tGrupos.Text = "";
        switch (t["bonus"])
        {
            case null:
                _tModoBonus.SelectedIndex = 0; break;
            case JsonValue v:
                _tModoBonus.SelectedIndex = 1; _tItem.SelectedItem = Datos.Items.FirstOrDefault(i => Datos.Clave(i) == Datos.Clave(v.ToString())); break;
            case JsonArray a when a.Any(x => x is JsonArray):
                _tModoBonus.SelectedIndex = 2;
                _tGrupos.Text = string.Join(Environment.NewLine, a.Select(g => g is JsonArray ga ? string.Join(", ", ga) : g?.ToString())); break;
            case JsonArray a:
                _tModoBonus.SelectedIndex = 2; _tGrupos.Text = string.Join(", ", a); break;
        }

        if (t["fecha"] is JsonObject f)
        {
            _tFecha.Checked = true;
            _tMes.Value = (int?)f["mes"] ?? 12;
            _tSemana.Value = (int?)f["semana"] ?? 2;
        }
        else _tSorteo.Checked = true;

        _tBanner.SelectedItem = (string?)t["banner"] ?? "(el de la plantilla)";
        if (_tBanner.SelectedIndex < 0) _tBanner.SelectedIndex = 0;
        if (t["id"] != null) _tAviso.Text = T("Torneo con número fijo (\"id\"): la fecha se define en \"calendario\" de torneos.json.", "Tournament with a fixed number (\"id\"): its date is set in torneos.json's \"calendario\".");
    }

    private void AplicarTorneo()
    {
        var t = TorneoActual();
        if (t == null) return;
        var errores = new List<string>();
        var nombre = _tNombre.Text.Trim();
        if (nombre == "" || nombre.Length > 28) errores.Add(T("El nombre tiene que tener de 1 a 28 letras.", "The name must have 1 to 28 letters."));
        if (_tPlantilla.SelectedItem is not Plantilla pl) { errores.Add(T("Elegí de qué torneo copia.", "Pick which tournament it copies.")); pl = null!; }

        JsonNode? participantes = null;
        if (pl != null)
            switch (_tModoPart.SelectedIndex)
            {
                case 0:
                    // Los huecos que ya tenía, si son de su rango; si no, unos del rango nuevo.
                    var (primero, n) = Datos.Huecos[pl.Rango];
                    participantes = _tHuecosOriginales is JsonArray h && h.Count > 0 && h.All(x => (int)x! >= primero && (int)x! < primero + n)
                        ? h.DeepClone()
                        : new JsonArray(Datos.HuecosAleatorios(pl.Rango).Select(x => (JsonNode)x).ToArray());
                    break;
                case 1:
                    participantes = new JsonObject { ["mejores"] = (int)_tEntre.Value }; break;
                case 2:
                    participantes = new JsonObject { ["peores"] = (int)_tEntre.Value }; break;
                default:
                    var lista = _tCustom.Items.Cast<object>().Select(x => x.ToString()!.Trim()).Where(x => x != "").ToArray();
                    if (lista.Length is < 1 or > 7) errores.Add(T("Custom Rivales tiene que tener de 1 a 7 monstruos.", "Custom rivals must have 1 to 7 monsters."));
                    participantes = new JsonArray(lista.Select(x => int.TryParse(x, out var n) ? (JsonNode)n : x).ToArray());
                    break;
            }

        JsonNode? bonus = null;
        if (_tModoBonus.SelectedIndex == 1)
        {
            if (_tItem.SelectedItem is not string item) errores.Add(T("Elegí el ítem del bonus.", "Pick the bonus item."));
            else bonus = item;
        }
        else if (_tModoBonus.SelectedIndex == 2)
        {
            var grupos = _tGrupos.Lines.Select(l => l.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .Where(g => g.Length > 0).ToList();
            var malos = grupos.SelectMany(g => g).Where(i => !Datos.ItemValido(i)).Distinct().ToList();
            if (grupos.Count == 0) errores.Add(T("Escribí al menos un ítem en los grupos.", "Write at least one item in the groups."));
            if (malos.Count > 0) errores.Add(T($"Estos ítems no existen: {string.Join(", ", malos)}.", $"These items don't exist: {string.Join(", ", malos)}."));
            JsonNode Item(string i) => int.TryParse(i, out var n) ? n : i;
            bonus = grupos.Count == 1
                ? new JsonArray(grupos[0].Select(Item).ToArray())
                : new JsonArray(grupos.Select(g => (JsonNode)new JsonArray(g.Select(Item).ToArray())).ToArray());
        }

        if (errores.Count > 0) { Avisar(_tAviso, string.Join("\n", errores)); return; }

        // Se reescribe el torneo con un orden fijo, conservando campos avanzados ("id", "meses", "imagenNombre", ...).
        var nuevo = new JsonObject { ["nombre"] = nombre, ["plantilla"] = pl!.Id };
        if (t["id"] != null) nuevo["id"] = t["id"]!.DeepClone();
        if (_tFecha.Checked && t["id"] == null) nuevo["fecha"] = new JsonObject { ["mes"] = (int)_tMes.Value, ["semana"] = (int)_tSemana.Value };
        if (_tBanner.SelectedIndex > 0) nuevo["banner"] = (string)_tBanner.SelectedItem!;
        var premios = _tPremios.Select(n => (int)n.Value).ToList();
        while (premios.Count > 0 && premios[^1] == 0) premios.RemoveAt(premios.Count - 1);
        if (premios.Count > 0) nuevo["premios"] = new JsonArray(premios.Select(x => (JsonNode)x).ToArray());
        if (bonus != null) nuevo["bonus"] = bonus;
        nuevo["participantes"] = participantes;
        foreach (var extra in new[] { "meses", "imagenNombre", "sorteo" })
            if (t[extra] != null) nuevo[extra] = t[extra]!.DeepClone();

        _torneos.Torneos[_listaTorneos.SelectedIndex] = nuevo;
        ListarTorneos();
        Exito(_tAviso, T("Aplicado. Acordate de \"Guardar torneos.json\".", "Applied. Remember to \"Save torneos.json\"."));
    }

    private void AgregarTorneo(bool duplicar)
    {
        JsonObject nuevo;
        if (duplicar && TorneoActual() is { } t)
        {
            nuevo = t.DeepClone().AsObject();
            nuevo["nombre"] = (string?)t["nombre"] + " 2";
            nuevo.Remove("id");
        }
        else
            nuevo = new JsonObject
            {
                ["nombre"] = T("Nuevo torneo", "New tournament"), ["plantilla"] = 0x3D,
                ["participantes"] = new JsonArray(Datos.HuecosAleatorios("E").Select(x => (JsonNode)x).ToArray())
            };

        _torneos.Torneos.Add(nuevo);
        ListarTorneos();
        _listaTorneos.SelectedIndex = _listaTorneos.Items.Count - 1;
    }

    private void BorrarTorneo()
    {
        if (TorneoActual() is not { } t) return;
        if (MessageBox.Show(T($"¿Borrar \"{t["nombre"]}\"?", $"Delete \"{t["nombre"]}\"?"), T("Torneos", "Tournaments"), MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        CerrarSelectorRivales();
        _torneos.Torneos.RemoveAt(_listaTorneos.SelectedIndex);
        ListarTorneos();
        Exito(_tAviso, T($"\"{t["nombre"]}\" borrado. Falta guardar torneos.json.", $"\"{t["nombre"]}\" deleted. torneos.json still needs saving."));
    }

    private void GuardarTorneos()
    {
        var problemas = ValidarTorneos();
        if (problemas.Count > 0 &&
            MessageBox.Show(T("Hay problemas:\n", "There are problems:\n") + string.Join("\n", problemas) + T("\n\n¿Guardar igual?", "\n\nSave anyway?"), T("Torneos", "Tournaments"), MessageBoxButtons.YesNo) != DialogResult.Yes)
            return;
        _torneos.Guardar(_repo.Torneos);
        Exito(_tAviso, T("torneos.json guardado.", "torneos.json saved."));
    }

    private List<string> ValidarTorneos()
    {
        var res = new List<string>();
        var nombresRivales = _repo.LeerRivales(_repo.Originales).Concat(_repo.LeerRivales(_repo.Jugadores)).Where(r => r.Activo)
            .SelectMany(r => new[] { r.Nombre.ToLowerInvariant(), Path.GetFileNameWithoutExtension(r.Archivo).ToLowerInvariant() }).ToHashSet();
        foreach (var t in _torneos.Torneos.OfType<JsonObject>())
        {
            var n = (string?)t["nombre"];
            if (t["banner"] is JsonValue b && !File.Exists(Path.Combine(Path.GetDirectoryName(_repo.Torneos)!, b.ToString().Replace('/', '\\'))))
                res.Add(T($"{n}: no existe la imagen {b}", $"{n}: image {b} doesn't exist"));
            if (t["participantes"] is JsonArray a)
                foreach (var x in a.OfType<JsonValue>().Select(v => v.ToString()))
                    if (!int.TryParse(x, out _) && !x.StartsWith("mejor ", StringComparison.OrdinalIgnoreCase)
                                                && !x.StartsWith("peor ", StringComparison.OrdinalIgnoreCase) && !nombresRivales.Contains(x.ToLowerInvariant()))
                        res.Add(T($"{n}: \"{x}\" no está en la lista de rivales", $"{n}: \"{x}\" is not in the rivals list"));
        }

        return res;
    }

    // =====================================================================================
    // Banners
    // =====================================================================================

    private PictureBox _bVista = null!;
    private TextBox _bNombre = null!;
    private ComboBox _bTorneo = null!;
    private Label _bEstado = null!;
    private Bitmap? _bResultado;

    private TabPage PestanaBanners()
    {
        var p = new TabPage("Banners") { Name = "banners" };
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(8) };
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        t.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(1100, 0),
            Text = T("Abrí la imagen que hizo la IA con fondo liso MAGENTA (o verde si el logo tiene violeta/rosa). " +
                   "El editor saca el fondo, la deja en 480×192 con transparencia y la guarda en imagenes/. " +
                   "La vista muestra el resultado sobre gris, negro, blanco y azul: si se ve el fondo viejo o un halo, pedile otra a la IA.",
                   "Open the AI-made image with a flat MAGENTA background (or green if the logo has purple/pink). " +
                   "The editor removes the background, makes it 480×192 with transparency and saves it in imagenes/. " +
                   "The preview shows the result over grey, black, white and blue: if you see the old background or a halo, ask the AI for another one.")
        });
        var fila = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        fila.Controls.Add(Boton(T("Abrir imagen…", "Open image…"), AbrirBanner));
        fila.Controls.Add(new Label { Text = T("Guardar como:", "Save as:"), AutoSize = true, Margin = new Padding(12, 8, 3, 3) });
        _bNombre = new TextBox { Width = 220 };
        fila.Controls.Add(_bNombre);
        fila.Controls.Add(new Label { Text = T(".png   para el torneo:", ".png   for the tournament:"), AutoSize = true, Margin = new Padding(3, 8, 3, 3) });
        _bTorneo = Combo([]);
        _bTorneo.Width = 300;
        fila.Controls.Add(_bTorneo);
        fila.Controls.Add(Boton(T("Guardar", "Save"), GuardarBanner));
        t.Controls.Add(fila);
        _bVista = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(30, 30, 30) };
        t.Controls.Add(_bVista);
        _bEstado = Aviso();
        t.Controls.Add(_bEstado);
        p.Controls.Add(t);
        p.Enter += (_, _) =>
        {
            _bTorneo.Items.Clear();
            _bTorneo.Items.Add(T("(ninguno, solo guardar la imagen)", "(none, just save the image)"));
            foreach (var x in _listaTorneos.Items) _bTorneo.Items.Add(x!);
            _bTorneo.SelectedIndex = 0;
        };
        return p;
    }

    private void AbrirBanner()
    {
        using var d = new OpenFileDialog
        {
            Filter = T("Imágenes", "Images") + "|*.png;*.jpg;*.jpeg;*.jfif;*.webp;*.bmp|" + T("Todos", "All") + "|*.*",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "\\Downloads"
        };
        if (d.ShowDialog() != DialogResult.OK) return;
        try
        {
            Cursor = Cursors.WaitCursor;
            var (res, fondo) = Croma.Procesar(d.FileName);
            _bResultado?.Dispose();
            _bResultado = res;
            _bVista.Image?.Dispose();
            _bVista.Image = Croma.Vista(res);
            var baseNombre = Path.GetFileNameWithoutExtension(d.FileName).ToLowerInvariant();
            foreach (var quitar in new[] { " magenta", " verde" }) baseNombre = baseNombre.Replace(quitar, "");
            _bNombre.Text = new string(baseNombre.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_').ToArray()).Trim('_');
            _bEstado.Text = T($"Fondo {fondo} quitado. Revisá la vista y guardá.", $"Background {fondo} removed. Check the preview and save.");
        }
        catch (Exception e)
        {
            _bEstado.Text = T($"No se pudo procesar {Path.GetFileName(d.FileName)}: ", $"Could not process {Path.GetFileName(d.FileName)}: ") + e.Message;
        }
        finally { Cursor = Cursors.Default; }
    }

    private void GuardarBanner()
    {
        if (_bResultado == null) { _bEstado.Text = T("Primero abrí una imagen.", "Open an image first."); return; }
        var nombre = new string(_bNombre.Text.Trim().ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_').ToArray());
        if (nombre == "") { _bEstado.Text = T("Poné un nombre de archivo.", "Enter a file name."); return; }
        Directory.CreateDirectory(_repo.Imagenes);
        var archivo = Path.Combine(_repo.Imagenes, nombre + ".png");
        if (File.Exists(archivo) && MessageBox.Show(T($"Ya existe {nombre}.png. ¿Reemplazarla?", $"{nombre}.png already exists. Replace it?"), "Banners", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        _bResultado.Save(archivo, System.Drawing.Imaging.ImageFormat.Png);
        var msg = T($"Guardada imagenes/{nombre}.png.", $"Saved imagenes/{nombre}.png.");
        if (_bTorneo.SelectedIndex > 0 && _torneos.Torneos[_bTorneo.SelectedIndex - 1] is JsonObject t)
        {
            t["banner"] = $"imagenes/{nombre}.png";
            _torneos.Guardar(_repo.Torneos);
            msg += T($" Asignada a \"{t["nombre"]}\" y torneos.json guardado.", $" Assigned to \"{t["nombre"]}\" and torneos.json saved.");
            ListarTorneos();
        }

        RecargarListasTorneo();
        _bEstado.Text = msg;
    }

    // =====================================================================================
    // Subir a GitHub
    // =====================================================================================

    private TextBox _gEstado = null!, _gMensaje = null!;
    private Label _gAviso = null!;
    private Button _gSubir = null!;

    private TabPage PestanaSubir()
    {
        var p = new TabPage(T("Subir a GitHub", "Upload to GitHub")) { Name = "subir" };
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(8) };
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(1100, 0),
            Text = T("Sube a la rama main el contenido de la liga (rivales, torneos, banners, competencias y liga.json). " +
                   "Los jugadores lo reciben la próxima vez que abran el juego.",
                   "Uploads the league content (rivals, tournaments, banners, competitions and liga.json) to the main branch. " +
                   "Players get it the next time they open the game.")
        });
        _gEstado = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, Font = new Font("Consolas", 9.5f), WordWrap = false };
        t.Controls.Add(_gEstado);
        var fila = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        fila.Controls.Add(new Label { Text = T("Descripción:", "Description:"), AutoSize = true, Margin = new Padding(3, 8, 3, 3) });
        _gMensaje = new TextBox { Width = 600, Text = T("Contenido de la liga", "League content") };
        fila.Controls.Add(_gMensaje);
        fila.Controls.Add(Boton(T("Actualizar", "Refresh"), ActualizarEstadoGit));
        _gSubir = Boton(T("Subir a GitHub", "Upload to GitHub"), Subir);
        fila.Controls.Add(_gSubir);
        _gAviso = Aviso();
        fila.Controls.Add(_gAviso);
        t.Controls.Add(fila);
        p.Controls.Add(t);
        return p;
    }

    private (int Codigo, string Salida) Git(params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = _repo.Raiz, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        // Sin consola no hay dónde escribir usuario y contraseña: si git los pide por la terminal, que falle en vez de
        // quedarse esperando para siempre (el inicio de sesión de GitHub en ventana sigue funcionando).
        psi.Environment["GIT_TERMINAL_PROMPT"] = "0";
        try
        {
            using var proc = Process.Start(psi)!;
            // Las dos salidas a la vez: leer una entera antes que la otra puede trabar a git si la otra se llena.
            var error = proc.StandardError.ReadToEndAsync();
            var salida = proc.StandardOutput.ReadToEnd() + error.Result;
            proc.WaitForExit();
            return (proc.ExitCode, salida.TrimEnd());
        }
        catch (Exception e)
        {
            return (-1, T("No se pudo ejecutar git: ", "Could not run git: ") + e.Message + T("\r\n(¿Está instalado Git?)", "\r\n(Is Git installed?)"));
        }
    }

    /// <summary>
    ///     git no deja hacer commits (ni el rebase del pull) sin nombre y correo. En una PC donde nunca se configuraron, se
    ///     guardan solo para el repositorio de la liga: la cuenta de GitHub con la que está logueado gh si la hay; si no, el
    ///     usuario de Windows. Devuelve qué se configuró, o null si ya estaba.
    /// </summary>
    private string? AsegurarIdentidadGit()
    {
        var nombre = Git("config", "user.name").Salida.Trim();
        var correo = Git("config", "user.email").Salida.Trim();
        if (nombre != "" && correo != "") return null;

        string? login = null, id = null;
        try
        {
            var psi = new ProcessStartInfo("gh") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in new[] { "api", "user", "--jq", ".login + \" \" + (.id | tostring)" }) psi.ArgumentList.Add(a);
            using var proc = Process.Start(psi)!;
            var error = proc.StandardError.ReadToEndAsync();
            var salida = proc.StandardOutput.ReadToEnd().Trim();
            _ = error.Result;
            if (proc.WaitForExit(20000) && proc.ExitCode == 0 && salida.Split(' ') is [var l, var i] && l != "") (login, id) = (l, i);
        }
        catch { /* sin GitHub CLI: se usa el usuario de Windows */ }

        var nuevoNombre = nombre != "" ? nombre : login ?? Environment.UserName;
        var nuevoCorreo = correo != "" ? correo
            : login != null ? $"{id}+{login}@users.noreply.github.com"
            : $"{Environment.UserName}@{Environment.MachineName}.editor-kokemon".Replace(' ', '_');
        if (nombre == "") Git("config", "--local", "user.name", nuevoNombre);
        if (correo == "") Git("config", "--local", "user.email", nuevoCorreo);
        return T($"(git no tenía nombre y correo en esta PC: se configuraron para esta liga como {nuevoNombre} <{nuevoCorreo}>)",
                 $"(git had no name and email on this PC: set for this league as {nuevoNombre} <{nuevoCorreo}>)");
    }

    /// <summary>
    ///     Las rutas del contenido que están en disco o en git. Con una que no está en ningún lado (boveda\ hasta que se
    ///     guarda el primer monstruo) git add y git commit fallan.
    /// </summary>
    private string[] RutasContenido() => _repo.Contenido
        .Where(p => Path.Exists(Path.Combine(_repo.Raiz, p)) || Git("ls-files", "--", p).Salida != "").ToArray();

    private void ActualizarEstadoGit()
    {
        var (_, estado) = Git(["status", "--porcelain", "--", .. RutasContenido()]);
        var (_, rama) = Git("branch", "--show-current");
        var pendientes = PendientesDeSubir();
        _gEstado.Text = T($"Rama: {rama}\r\n\r\n", $"Branch: {rama}\r\n\r\n")
            + (pendientes > 0 ? T($"Hay {pendientes} subida(s) guardada(s) que todavía no llegaron a GitHub: \"Subir a GitHub\" las manda.\r\n\r\n",
                $"There are {pendientes} saved upload(s) that have not reached GitHub yet: \"Upload to GitHub\" sends them.\r\n\r\n") : "")
            + (estado == "" ? T("No hay cambios de contenido para subir.", "There are no content changes to upload.") :
            T("Cambios para subir (M = modificado, ?? = nuevo, D = borrado):\r\n", "Changes to upload (M = modified, ?? = new, D = deleted):\r\n") + estado.Replace("\n", "\r\n"));
    }

    /// <summary>Commits locales de la rama que todavía no están en GitHub (según lo último que se bajó de origin).</summary>
    private int PendientesDeSubir()
    {
        var (codigo, salida) = Git("rev-list", "--count", "@{u}..HEAD");
        return codigo == 0 && int.TryParse(salida.Trim(), out var n) ? n : 0;
    }

    private async void Subir()
    {
        var problemas = ValidarTorneos();
        if (problemas.Count > 0) { Avisar(_gAviso, T("Antes de subir, corregí: ", "Before uploading, fix: ") + string.Join("; ", problemas)); return; }
        var (_, rama) = Git("branch", "--show-current");
        if (rama != "main") { Avisar(_gAviso, T($"Estás en la rama \"{rama}\". El lanzador baja el contenido de main.", $"You are on branch \"{rama}\". The launcher downloads the content from main.")); return; }
        var (_, estado) = Git(["status", "--porcelain", "--", .. RutasContenido()]);
        // Cambios ya guardados en git que no llegaron a GitHub (por ejemplo, una subida anterior que falló en el push).
        var pendientes = PendientesDeSubir();
        if (estado == "" && pendientes == 0) { Avisar(_gAviso, T("No hay cambios de contenido para subir.", "There are no content changes to upload.")); return; }
        // Sin ventana de confirmación (con muchos cambios no entraba en la pantalla y se le perdían los botones): la lista
        // queda en el cuadro de arriba y un segundo clic confirma.
        ActualizarEstadoGit();
        var cantidad = estado.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
        var que = estado != "" ? T($"los {cantidad} cambios de la lista de arriba", $"the {cantidad} changes listed above")
            : T($"{pendientes} subida(s) guardada(s) que no llegaron a GitHub", $"{pendientes} saved upload(s) that did not reach GitHub");
        if (!Confirmar("subir " + estado + pendientes, T($"Se van a subir a GitHub (main) {que}.", $"Going to upload to GitHub (main) {que}."), _gAviso)) return;
        Exito(_gAviso, T("Subiendo a GitHub... (si aparece una ventana para entrar a GitHub, completala)", "Uploading to GitHub... (if a GitHub sign-in window shows up, complete it)"));

        Cursor = Cursors.WaitCursor;
        _gSubir.Enabled = false;
        var log = new List<string>();
        try
        {
            var mensaje = _gMensaje.Text.Trim() == "" ? T("Contenido de la liga", "League content") : _gMensaje.Text.Trim();
            var pasos = new List<string[]>();
            var rutas = RutasContenido();
            if (estado != "")
            {
                pasos.Add(new[] { "add", "-A", "--" }.Concat(rutas).ToArray());
                pasos.Add(new[] { "commit", "-m", mensaje, "--" }.Concat(rutas).ToArray());
            }
            pasos.Add(new[] { "pull", "--rebase", "--autostash" });
            pasos.Add(new[] { "push", "origin", "main" });
            // git corre fuera de la ventana: mientras sube (o espera el inicio de sesión) el editor no se congela.
            await Task.Run(() =>
            {
                if (AsegurarIdentidadGit() is { } identidad) log.Add(identidad);
                foreach (var paso in pasos)
                {
                    var (codigo, salida) = Git(paso);
                    log.Add($"> git {string.Join(' ', paso.Take(3))}\r\n{salida}");
                    if (codigo != 0) throw new Exception(T($"git {paso[0]} falló", $"git {paso[0]} failed"));
                }
            });

            Exito(_gAviso, T("Listo: subido a GitHub. Los jugadores lo reciben la próxima vez que abran el juego.", "Done: uploaded to GitHub. Players get it the next time they open the game."));
        }
        catch (Exception e)
        {
            Avisar(_gAviso, T("No se pudo subir: ", "Could not upload: ") + e.Message + T(". El detalle está en el cuadro de arriba.", ". The details are in the box above."));
        }
        finally
        {
            Cursor = Cursors.Default;
            _gSubir.Enabled = true;
            ActualizarEstadoGit();
            _gEstado.AppendText("\r\n\r\n" + string.Join("\r\n\r\n", log));
        }
    }

    // =====================================================================================
    // Ayudas de interfaz
    // =====================================================================================

    private static Button Boton(string texto, Action accion)
    {
        var b = new Button { Text = texto, AutoSize = true, Padding = new Padding(6, 2, 6, 2) };
        b.Click += (_, _) => accion();
        return b;
    }

    // Los avisos van en rojo al lado de los botones, no en ventanas: una ventana bloquea el editor hasta que se cierra.

    private static Label Aviso(int ancho = 800) =>
        new() { AutoSize = true, ForeColor = Color.DarkRed, Margin = new Padding(12, 8, 3, 3), MaximumSize = new Size(ancho, 0) };

    // Errores y advertencias en rojo; lo que salió bien, en verde.
    private static void Avisar(Label aviso, string texto)
    {
        aviso.ForeColor = Color.DarkRed;
        aviso.Text = texto;
    }

    private static void Exito(Label aviso, string texto)
    {
        aviso.ForeColor = Color.DarkGreen;
        aviso.Text = texto;
    }

    private static void Avisar(Label aviso, bool bien, string texto)
    {
        if (bien) Exito(aviso, texto);
        else Avisar(aviso, texto);
    }

    private static ComboBox Combo(object[] items)
    {
        var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
        c.Items.AddRange(items);
        if (items.Length > 0) c.SelectedIndex = 0;
        return c;
    }

    private static DataGridView Grilla() => new()
    {
        Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect, EditMode = DataGridViewEditMode.EditOnEnter
    };

    // Columnas de solo lectura: el nombre interno queda en español; el encabezado, en el idioma de la liga.
    private static readonly Dictionary<string, string> EncabezadosEn = new()
    {
        ["Archivo"] = "File", ["Entrenador"] = "Trainer", ["Estado"] = "Status", ["Exportado"] = "Exported", ["Liga original"] = "Original league", ["Versión"] = "Version", ["Nombre"] = "Name",
        ["Origen"] = "Origin", ["Rango"] = "Rank", ["Raza"] = "Breed"
    };

    private static DataGridViewTextBoxColumn Solo(string nombre, int ancho) =>
        new() { Name = nombre, HeaderText = T(nombre, EncabezadosEn.GetValueOrDefault(nombre, nombre)), Width = ancho, ReadOnly = true };

    private static void Fila(TableLayoutPanel t, string etiqueta, Control c, string? ayuda = null)
    {
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.Controls.Add(new Label { Text = etiqueta, AutoSize = true, Margin = new Padding(3, 7, 3, 3) });
        if (ayuda == null) { t.Controls.Add(c); return; }
        var panel = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
        panel.Controls.Add(c);
        panel.Controls.Add(new Label { Text = ayuda, AutoSize = true, ForeColor = Color.DimGray, MaximumSize = new Size(700, 0) });
        t.Controls.Add(panel);
    }
}
