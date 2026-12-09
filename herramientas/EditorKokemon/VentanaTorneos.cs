using System.Text.Json.Nodes;
using EditorKokemon.Torneo;

namespace EditorKokemon;

/// <summary>
///     Pestaña Competencias: las competencias de la liga (competencias\definiciones\&lt;id&gt;.json). A la izquierda la
///     lista; a la derecha, arriba la configuración (requisitos, formato, ordenamiento y puntos) y abajo sus instancias
///     por año, con los participantes, los descalificados, la inscripción desde la bóveda, los combates y la tabla.
///     La configuración se guarda con su botón; lo de las instancias (inscripciones, sorteo, resultados) se guarda solo.
/// </summary>
public sealed partial class Ventana
{
    private ListBox _kLista = null!, _kRequisitos = null!, _kInstancias = null!;
    private TextBox _kNombre = null!, _kDescripcion = null!, _kFiltro = null!;
    private ComboBox _kRango = null!, _kFormatoArmado = null!, _kRanura = null!, _kEtapaVer = null!;
    private CheckBox _kExportadoDelAnio = null!, _kFechaSi = null!;
    private NumericUpDown _kMax = null!, _kPuntosCampeon = null!, _kPuntosSub = null!, _kAnioNuevo = null!;
    private DateTimePicker _kFecha = null!;
    private Label _kAviso = null!, _kAvisoInst = null!, _kCampeones = null!, _kEstado = null!, _kPodio = null!;
    private TextBox _kExcepcion = null!;
    private DataGridView _kParticipantes = null!, _kDescalificados = null!, _kBoveda = null!, _kCombates = null!, _kTabla = null!;
    private TabControl _kTabsInst = null!;
    private readonly EditorEtapa[] _kEtapas = new EditorEtapa[2];

    // Editor de un requisito
    private ComboBox _kReqTipo = null!, _kReqOp = null!, _kReqRango = null!, _kReqStat = null!, _kReqStat2 = null!;
    private NumericUpDown _kReqAnios = null!, _kReqMeses = null!, _kReqNumero = null!;
    private Control[] _kReqCampos = [];

    // Resultado de un combate
    private Label _kVidaEtiquetaA = null!, _kVidaEtiquetaB = null!;
    private NumericUpDown _kVidaA = null!, _kVidaB = null!;
    private Label _kCombateElegido = null!;

    private Competencia? _kComp;
    private string? _kArchivo; // null: competencia nueva, sin guardar
    private List<Requisito> _kReqs = [];
    private Dictionary<string, (Ficha Ficha, MonstruoGuardado Monstruo, string Origen)> _kFichas = new();
    private bool _kCargando;
    private readonly Random _kAzar = new();

    private Instancia? InstanciaElegida => _kInstancias.SelectedItem is ItemInstancia it ? it.Instancia : null;

    private string? _kConfirmar;
    private DateTime _kConfirmarHasta;

    /// <summary>Sin ventanas: la primera vez avisa en rojo; un segundo clic en los próximos 8 segundos confirma.</summary>
    private bool Confirmar(string clave, string mensaje, Label aviso)
    {
        if (_kConfirmar == clave && DateTime.Now <= _kConfirmarHasta) { _kConfirmar = null; return true; }
        _kConfirmar = clave;
        _kConfirmarHasta = DateTime.Now.AddSeconds(8);
        Avisar(aviso, mensaje + T(" Hacé clic de nuevo para confirmar.", " Click again to confirm."));
        return false;
    }

    private sealed record ItemCompetencia(string Archivo, string Nombre)
    {
        public override string ToString() => Nombre;
    }

    private sealed record ItemInstancia(Instancia Instancia)
    {
        public override string ToString() =>
            $"{Instancia.Anio} — {Torneo.Instancia.NombreEstado(Instancia.Estado)}" + (FechaTexto(Instancia.FechaReal) is { } f ? $" — {f}" : "");
    }

    private sealed record Opcion(string Clave, string Texto)
    {
        public override string ToString() => Texto;
    }

    private static string? FechaTexto(string? iso) =>
        DateTime.TryParse(iso, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d.ToString("dd/MM/yyyy") : null;

    private static ComboBox ComboOpciones(IEnumerable<Opcion> opciones, int ancho = 160)
    {
        var c = Combo(opciones.Cast<object>().ToArray());
        c.Width = ancho;
        return c;
    }

    private static void Elegir(ComboBox c, string? clave)
    {
        for (var i = 0; i < c.Items.Count; i++)
            if (c.Items[i] is Opcion o && o.Clave == (clave ?? "")) { c.SelectedIndex = i; return; }
        if (c.Items.Count > 0) c.SelectedIndex = 0;
    }

    private static string? Clave(ComboBox c) => (c.SelectedItem as Opcion)?.Clave is { Length: > 0 } k ? k : null;

    private static NumericUpDown Numero(int min, int max, int valor, int ancho = 55) =>
        new() { Minimum = min, Maximum = max, Value = Math.Clamp(valor, min, max), Width = ancho };

    private static Label Etiqueta(string texto) => new() { Text = texto, AutoSize = true, Margin = new Padding(3, 7, 3, 3) };

    private static FlowLayoutPanel Renglon(params Control[] cs)
    {
        var f = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = Padding.Empty, MaximumSize = new Size(900, 0) };
        f.Controls.AddRange(cs);
        return f;
    }

    private static IEnumerable<Opcion> OpcionesStats(bool conTotal) =>
        Stats.Claves.Concat(conTotal ? ["total"] : []).Select(s => new Opcion(s, Stats.Nombre(s)));

    // =====================================================================================
    // Armado de la pestaña
    // =====================================================================================

    private TabPage PestanaCompetenciasLiga()
    {
        var p = new TabPage(T("Competencias", "Competitions")) { Name = "torneosLiga" };
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(6) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // ---- Izquierda: la lista ----
        var izq = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        izq.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        izq.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        izq.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        izq.Controls.Add(new Label { Text = T("Competencias", "Competitions"), AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
        _kLista = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
        _kLista.SelectedIndexChanged += (_, _) => { if (!_kCargando && _kLista.SelectedItem is ItemCompetencia it) CargarCompetenciaLiga(it.Archivo); };
        izq.Controls.Add(_kLista);
        var bIzq = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        bIzq.Controls.Add(Boton(T("Nueva", "New"), NuevaCompetenciaLiga));
        bIzq.Controls.Add(Boton(T("Borrar", "Delete"), BorrarCompetenciaLiga));
        izq.Controls.Add(bIzq);
        t.Controls.Add(izq, 0, 0);

        // ---- Derecha: configuración arriba, instancias abajo ----
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6 };
        split.Panel1.Controls.Add(PanelConfiguracion());
        split.Panel2.Controls.Add(PanelInstancias());
        t.Controls.Add(split, 1, 0);
        p.Controls.Add(t);
        p.HandleCreated += (_, _) => { try { split.SplitterDistance = 300; } catch { /* ventana chica */ } };

        CargarFichas();
        CargarListaCompetenciasLiga(null);
        return p;
    }

    private Control PanelConfiguracion()
    {
        var panel = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        var t = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Location = new Point(0, 0), Padding = new Padding(0, 0, 12, 6) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _kNombre = new TextBox { Width = 320 };
        _kRango = ComboOpciones(new[] { new Opcion("", T("Sin rango", "No rank")) }.Concat(Reglas.Rangos.Select(r => new Opcion(r, r))), 90);
        Fila(t, T("Nombre:", "Name:"), Renglon(_kNombre, Etiqueta(T("Rango:", "Rank:")), _kRango));
        _kDescripcion = new TextBox { Multiline = true, Width = 640, Height = 44, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true };
        Fila(t, T("Descripción:", "Description:"), _kDescripcion);

        // Requisitos: la lista y, abajo, el editor de uno.
        _kRequisitos = new ListBox { Width = 640, Height = 74, IntegralHeight = false };
        // Sin requisitos la lista muestra un renglón de aviso que no es un requisito: elegirlo no carga nada.
        _kRequisitos.SelectedIndexChanged += (_, _) => { var i = _kRequisitos.SelectedIndex; if (i >= 0 && i < _kReqs.Count) MostrarRequisito(_kReqs[i]); };
        _kReqTipo = ComboOpciones(Requisito.Tipos.Select(x => new Opcion(x, Requisito.NombreTipo(x))), 300);
        _kReqTipo.SelectedIndexChanged += (_, _) => CamposRequisito();
        _kReqStat = ComboOpciones(OpcionesStats(true), 105);
        _kReqStat2 = ComboOpciones(OpcionesStats(false), 105);
        _kReqOp = ComboOpciones(Requisito.Operadores.Select(o => new Opcion(o, Requisito.NombreOp(o))), 130);
        _kReqRango = ComboOpciones(new[] { new Opcion("", T("el de la competencia", "the competition's")) }.Concat(Reglas.Rangos.Select(r => new Opcion(r, r))), 140);
        _kReqAnios = Numero(0, 20, 1, 45);
        _kReqMeses = Numero(0, 11, 0, 45);
        _kReqNumero = Numero(-9999, 9999, 0, 65);
        var lAnios = Etiqueta(T("años", "years"));
        var lMeses = Etiqueta(T("meses", "months"));
        var lY = Etiqueta(T("y", "and"));
        _kReqCampos = [_kReqStat, lY, _kReqStat2, _kReqOp, _kReqRango, _kReqAnios, lAnios, _kReqMeses, lMeses, _kReqNumero];
        var reqEditor = Renglon(_kReqTipo, _kReqStat, lY, _kReqStat2, _kReqOp, _kReqRango, _kReqAnios, lAnios, _kReqMeses, lMeses, _kReqNumero);
        var reqBotones = Renglon(Boton(T("Agregar requisito", "Add requirement"), () => GuardarRequisito(false)),
            Boton(T("Reemplazar el elegido", "Replace the selected one"), () => GuardarRequisito(true)),
            Boton(T("Quitar el elegido", "Remove the selected one"), QuitarRequisito));
        var req = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
        req.Controls.AddRange([_kRequisitos, reqEditor, reqBotones]);
        Fila(t, T("Requisitos:", "Requirements:"), req);
        CamposRequisito();

        _kExportadoDelAnio = new CheckBox { AutoSize = true, Checked = true, Text = T("Los participantes tienen que venir de un exportado del año de la instancia", "Participants must come from an export of the instance's year") };
        _kMax = Numero(2, Reglas.MaxParticipantes, Reglas.MaxParticipantes);
        Fila(t, "", Renglon(_kExportadoDelAnio, Etiqueta(T("Máximo de participantes:", "Max participants:")), _kMax));

        // Formato: uno armado de antemano y las dos etapas.
        _kFormatoArmado = Combo(Formatos.Lista.Select(f => (object)f.Nombre).ToArray());
        _kFormatoArmado.Width = 300;
        Fila(t, T("Formato:", "Format:"), Renglon(_kFormatoArmado, Boton(T("Usar este formato", "Use this format"), () =>
        {
            MostrarEtapas(Formatos.Lista[Math.Max(0, _kFormatoArmado.SelectedIndex)].Etapas());
            ExitoK(T("Formato cargado: ajustalo si hace falta y guardá la competencia.", "Format loaded: adjust it if needed and save the competition."));
        })));
        for (var i = 0; i < 2; i++)
        {
            _kEtapas[i] = new EditorEtapa(i);
            Fila(t, T($"Etapa {i + 1}:", $"Stage {i + 1}:"), _kEtapas[i].Panel);
        }

        _kPuntosCampeon = Numero(0, 999, 2);
        _kPuntosSub = Numero(0, 999, 1);
        Fila(t, T("Puntos que otorga:", "Points awarded:"), Renglon(Etiqueta(T("campeón", "champion")), _kPuntosCampeon, Etiqueta(T("subcampeón", "runner-up")), _kPuntosSub));

        _kAviso = Aviso(600);
        Fila(t, "", Renglon(Boton(T("Guardar competencia", "Save competition"), GuardarCompetenciaLiga), _kAviso));
        _kCampeones = new Label { AutoSize = true, MaximumSize = new Size(760, 0), ForeColor = Color.DimGray };
        Fila(t, T("Campeones:", "Champions:"), _kCampeones);

        panel.Controls.Add(t);
        return panel;
    }

    /// <summary>Los controles de una etapa del formato.</summary>
    private sealed class EditorEtapa
    {
        public readonly FlowLayoutPanel Panel;
        private readonly ComboBox _tipo, _orden, _criterio, _stat, _stat2;
        private readonly NumericUpDown _vueltas, _grupos, _rondas, _clasifican, _cuadro, _plazasPre, _pvko, _pv, _pe, _pd, _pdko;
        private readonly CheckBox _desc;
        private readonly Label _lOrden, _lMenos;
        private readonly Control[] _lVueltas, _lGrupos, _lRondas, _lClasifican, _lCuadro, _lPuntos, _lCriterio;

        public EditorEtapa(int indice)
        {
            var tipos = Etapa.Tipos.Select(x => new Opcion(x, Etapa.NombreTipo(x)));
            if (indice == 1) tipos = new[] { new Opcion("", T("(sin segunda etapa)", "(no second stage)")) }.Concat(tipos);
            _tipo = ComboOpciones(tipos, 280);
            _vueltas = Numero(1, 2, 1, 40);
            _grupos = Numero(2, 8, 2, 40);
            _rondas = Numero(0, 19, 0, 45);
            _clasifican = Numero(1, 16, 1, 45);
            _cuadro = Numero(2, 32, 8, 45);
            _plazasPre = Numero(1, 32, 1, 45);
            _pvko = Numero(0, 99, 3, 40);
            _pv = Numero(0, 99, 3, 40);
            _pdko = Numero(0, 99, 0, 40);
            _pe = Numero(0, 99, 1, 40);
            _pd = Numero(0, 99, 0, 40);
            _orden = ComboOpciones(Orden.Tipos.Select(x => new Opcion(x, Orden.NombreTipo(x))), 300);
            _criterio = ComboOpciones(Orden.Criterios.Select(x => new Opcion(x, Orden.NombreCriterio(x))), 290);
            _stat = ComboOpciones(Stats.Claves.Select(x => new Opcion(x, Stats.Nombre(x))), 120);
            _stat2 = ComboOpciones(Stats.Claves.Select(x => new Opcion(x, Stats.Nombre(x))), 120);
            _lMenos = Etiqueta(T("y", "and"));
            _desc = new CheckBox { AutoSize = true, Checked = true, Text = T("de mayor a menor", "highest first"), Margin = new Padding(3, 6, 3, 3) };
            _lVueltas = [Etiqueta(T("vueltas", "rounds")), _vueltas];
            _lGrupos = [Etiqueta(T("grupos", "groups")), _grupos];
            _lRondas = [Etiqueta(T("rondas (0 = según participantes)", "rounds (0 = by participants)")), _rondas];
            _lClasifican = [Etiqueta(T("pasan", "go through")), _clasifican];
            // Preliminar: "clasifican [4]; las últimas [1] plazas se juegan en preliminares (todos contra todos entre los demás)".
            _lCuadro = [Etiqueta(T("plazas para la etapa siguiente", "places for the next stage")), _cuadro,
                Etiqueta(T("de las cuales las últimas", "of which the last")), _plazasPre,
                Etiqueta(T("se juegan en preliminares (todos contra todos entre los que no entran directo)", "are played in preliminaries (round robin among those who don't go straight in)"))];
            _lPuntos = [Etiqueta(T("puntos: victoria por KO", "points: KO win")), _pvko, Etiqueta(T("victoria", "win")), _pv, Etiqueta(T("empate", "draw")), _pe,
                Etiqueta(T("derrota", "loss")), _pd, Etiqueta(T("derrota por KO", "KO loss")), _pdko];
            _lCriterio = [_criterio, _stat, _lMenos, _stat2, _desc];
            Panel = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = new Size(900, 0), Margin = Padding.Empty };
            Panel.Controls.Add(_tipo);
            Panel.Controls.AddRange([.. _lVueltas, .. _lGrupos, .. _lRondas, .. _lCuadro, .. _lClasifican, .. _lPuntos]);
            _lOrden = Etiqueta(T("orden:", "order:"));
            Panel.Controls.Add(_lOrden);
            Panel.Controls.Add(_orden);
            Panel.Controls.AddRange(_lCriterio);
            _tipo.SelectedIndexChanged += (_, _) => Visibles();
            _orden.SelectedIndexChanged += (_, _) => Visibles();
            _criterio.SelectedIndexChanged += (_, _) => Visibles();
            Visibles();
        }

        private bool EsUltima { get; set; } = true;

        public void Mostrar(Etapa? e, bool ultima)
        {
            EsUltima = ultima;
            Elegir(_tipo, e?.Tipo ?? "");
            e ??= new Etapa();
            _vueltas.Value = Math.Clamp(e.Vueltas, 1, 2);
            _grupos.Value = Math.Clamp(e.Grupos, 2, 8);
            _rondas.Value = Math.Clamp(e.Rondas, 0, 19);
            _clasifican.Value = Math.Clamp(e.Clasifican, 1, 16);
            _cuadro.Value = Math.Clamp(e.Cuadro, 2, 32);
            _plazasPre.Value = Math.Clamp(e.PlazasPreliminar, 1, 32);
            _pv.Value = Math.Clamp(e.PuntosVictoria, 0, 99);
            _pe.Value = Math.Clamp(e.PuntosEmpate, 0, 99);
            _pd.Value = Math.Clamp(e.PuntosDerrota, 0, 99);
            _pvko.Value = Math.Clamp(e.PuntosGanador(true), 0, 99);
            _pdko.Value = Math.Clamp(e.PuntosPerdedor(true), 0, 99);
            Elegir(_orden, e.Orden.Tipo);
            Elegir(_criterio, e.Orden.Criterio ?? "total");
            Elegir(_stat, e.Orden.Stat ?? "poder");
            Elegir(_stat2, e.Orden.Stat2 ?? "inteligencia");
            _desc.Checked = e.Orden.Descendente;
            Visibles();
        }

        public void Ultima(bool ultima)
        {
            EsUltima = ultima;
            Visibles();
        }

        public Etapa? Leer() => Clave(_tipo) is not { } tipo
            ? null
            : new Etapa
            {
                Tipo = tipo, Vueltas = (int)_vueltas.Value, Grupos = (int)_grupos.Value, Rondas = (int)_rondas.Value, Clasifican = (int)_clasifican.Value,
                Cuadro = (int)_cuadro.Value, PlazasPreliminar = (int)_plazasPre.Value, PuntosVictoria = (int)_pv.Value, PuntosEmpate = (int)_pe.Value, PuntosDerrota = (int)_pd.Value,
                PuntosVictoriaKo = (int)_pvko.Value, PuntosDerrotaKo = (int)_pdko.Value,
                Orden = new Orden
                {
                    Tipo = Clave(_orden) ?? "aleatorio", Criterio = Clave(_orden) == "criterio" ? Clave(_criterio) : null, Descendente = _desc.Checked,
                    Stat = Clave(_orden) == "criterio" && Clave(_criterio) is "difStats" or "difStatResto" ? Clave(_stat) : null,
                    Stat2 = Clave(_orden) == "criterio" && Clave(_criterio) == "difStats" ? Clave(_stat2) : null
                }
            };

        public event Action? Cambio;

        private void Visibles()
        {
            var tipo = Clave(_tipo);
            void Ver(Control[] cs, bool si) { foreach (var c in cs) c.Visible = si; }
            Ver(_lVueltas, tipo is "liga" or "grupos" or "preliminar");
            Ver(_lGrupos, tipo == "grupos");
            Ver(_lRondas, tipo == "suizo");
            Ver(_lCuadro, tipo == "preliminar");
            Ver(_lClasifican, tipo is "grupos" || (!EsUltima && tipo is "liga" or "suizo"));
            Ver(_lPuntos, tipo is "liga" or "grupos" or "suizo" or "preliminar");
            var criterio = Clave(_orden) == "criterio";
            Ver(_lCriterio, criterio);
            _stat.Visible = criterio && Clave(_criterio) is "difStats" or "difStatResto";
            _lMenos.Visible = _stat2.Visible = criterio && Clave(_criterio) == "difStats";
            _lOrden.Text = tipo == "preliminar" ? T("entran directo por:", "straight in by:") : T("orden:", "order:");
            foreach (Control c in Panel.Controls) if (c != _tipo) c.Enabled = tipo != null;
            Cambio?.Invoke();
        }

        public ComboBox Tipo => _tipo;
    }

    private Control PanelInstancias()
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 250));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var izq = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        izq.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        izq.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        izq.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        izq.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        izq.Controls.Add(new Label { Text = T("Instancias (por año del juego)", "Instances (by game year)"), AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
        _kInstancias = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
        _kInstancias.SelectedIndexChanged += (_, _) => { if (!_kCargando) MostrarInstancia(); };
        izq.Controls.Add(_kInstancias);
        _kAnioNuevo = Numero(1000, 9999, 1000, 60);
        izq.Controls.Add(Renglon(Etiqueta(T("Año:", "Year:")), _kAnioNuevo, Boton(T("Nueva instancia", "New instance"), NuevaInstancia)));
        izq.Controls.Add(Renglon(Boton(T("Borrar instancia", "Delete instance"), BorrarInstancia)));
        t.Controls.Add(izq, 0, 0);

        var der = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        der.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        der.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        der.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _kFechaSi = new CheckBox { AutoSize = true, Text = T("Fecha real:", "Real date:"), Margin = new Padding(3, 6, 0, 3) };
        _kFecha = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 110, Enabled = false };
        _kFechaSi.CheckedChanged += (_, _) => { _kFecha.Enabled = _kFechaSi.Checked; if (!_kCargando) GuardarFecha(); };
        _kFecha.ValueChanged += (_, _) => { if (!_kCargando) GuardarFecha(); };
        _kRanura = ComboOpciones(new[] { new Opcion("", T("(ninguna)", "(none)")) }.Concat(Enumerable.Range(8, 7).Select(r => new Opcion(r.ToString(), T($"ranura {r}", $"slot {r}")))), 100);
        _kEstado = new Label { AutoSize = true, Margin = new Padding(12, 7, 3, 3), Font = new Font(Font, FontStyle.Bold) };
        der.Controls.Add(Renglon(_kFechaSi, _kFecha, Etiqueta(T("Modo VS:", "VS mode:")), _kRanura,
            Boton(T("Armar la ranura", "Build the slot"), ArmarRanura), _kEstado));

        _kAvisoInst = Aviso(700);
        der.Controls.Add(Renglon(Boton(T("Iniciar (sortear)", "Start (draw)"), IniciarInstancia),
            Boton(T("Volver a la inscripción", "Back to registration"), ReiniciarInstancia),
            Boton(T("Revalidar inscriptos", "Revalidate entrants"), RevalidarInstancia),
            Boton(T("Ver en la Kokedex", "See in the Kokedex"), () => ArmarKokedex(true, _kAvisoInst)), _kAvisoInst));

        _kTabsInst = new TabControl { Dock = DockStyle.Fill };
        _kTabsInst.TabPages.Add(PaginaParticipantes());
        _kTabsInst.TabPages.Add(PaginaDescalificados());
        _kTabsInst.TabPages.Add(PaginaInscribir());
        _kTabsInst.TabPages.Add(PaginaCombates());
        _kTabsInst.TabPages.Add(PaginaTabla());
        der.Controls.Add(_kTabsInst);
        t.Controls.Add(der, 1, 0);
        return t;
    }

    private DataGridView GrillaK(params (string Nombre, string En, int Ancho)[] columnas)
    {
        var g = Grilla();
        g.ReadOnly = true;
        g.AllowUserToResizeRows = false;
        foreach (var (n, en, a) in columnas)
            g.Columns.Add(new DataGridViewTextBoxColumn { Name = n, HeaderText = T(n, en), Width = a, ReadOnly = true });
        return g;
    }

    private TabPage PaginaParticipantes()
    {
        var p = new TabPage(T("Participantes", "Participants"));
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 };
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _kParticipantes = GrillaK(("Nombre", "Name", 110), ("Entrenador", "Trainer", 90), ("Raza", "Breed", 140), ("Rango", "Rank", 50),
            ("Edad", "Age", 60), ("Total", "Total", 55), ("Exportado", "Export", 70), ("Bóveda", "Vault", 200), ("Excepción", "Exception", 300));
        _kParticipantes.Columns["Excepción"]!.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _kParticipantes.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        t.Controls.Add(_kParticipantes);
        t.Controls.Add(Renglon(Boton(T("Quitar de la instancia", "Remove from the instance"), () => QuitarInscripto(_kParticipantes))));
        p.Controls.Add(t);
        return p;
    }

    private TabPage PaginaDescalificados()
    {
        var p = new TabPage(T("Descalificados", "Disqualified"));
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 };
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _kDescalificados = GrillaK(("Nombre", "Name", 110), ("Entrenador", "Trainer", 90), ("Raza", "Breed", 140), ("Motivo", "Reason", 520));
        _kDescalificados.Columns["Motivo"]!.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _kDescalificados.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        t.Controls.Add(_kDescalificados);
        _kExcepcion = new TextBox { Width = 360, PlaceholderText = T("motivo de la excepción", "reason for the exception") };
        t.Controls.Add(Renglon(Boton(T("Quitar de la instancia", "Remove from the instance"), () => QuitarInscripto(_kDescalificados)),
            Etiqueta(T("Excepción:", "Exception:")), _kExcepcion, Boton(T("Otorgar excepción e inscribir", "Grant exception and register"), OtorgarExcepcion)));
        p.Controls.Add(t);
        return p;
    }

    private TabPage PaginaInscribir()
    {
        var p = new TabPage(T("Inscribir desde la bóveda", "Register from the vault"));
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3 };
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _kFiltro = new TextBox { Width = 220, PlaceholderText = T("nombre, entrenador o raza", "name, trainer or breed") };
        _kFiltro.TextChanged += (_, _) => MostrarBovedaK();
        t.Controls.Add(Renglon(Etiqueta(T("Buscar:", "Search:")), _kFiltro, Boton(T("Releer la bóveda", "Reload the vault"), () => { CargarFichas(); MostrarBovedaK(); })));
        _kBoveda = GrillaK(("Nombre", "Name", 110), ("Entrenador", "Trainer", 90), ("Raza", "Breed", 140), ("Rango", "Rank", 50),
            ("Edad", "Age", 60), ("Total", "Total", 55), ("Exportado", "Export", 70), ("Origen", "Origin", 260));
        _kBoveda.MultiSelect = true;
        _kBoveda.CellDoubleClick += (_, _) => InscribirElegidos();
        t.Controls.Add(_kBoveda);
        t.Controls.Add(Renglon(Boton(T("Inscribir los elegidos", "Register the selected ones"), InscribirElegidos),
            new Label { AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(9, 8, 3, 3),
                Text = T("Se validan los requisitos: el que no cumple queda en Descalificados con el motivo.", "Requirements are checked: whoever fails goes to Disqualified with the reason.") }));
        p.Controls.Add(t);
        return p;
    }

    private TabPage PaginaCombates()
    {
        var p = new TabPage(T("Combates", "Fights"));
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4 };
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _kEtapaVer = Combo([]);
        _kEtapaVer.Width = 320;
        _kEtapaVer.SelectedIndexChanged += (_, _) => { if (!_kCargando) MostrarCombates(); };
        t.Controls.Add(Renglon(Etiqueta(T("Etapa:", "Stage:")), _kEtapaVer));
        _kCombates = GrillaK(("Ronda", "Round", 55), ("Grupo", "Group", 55), ("A", "A", 150), ("B", "B", 150), ("Resultado", "Result", 330));
        _kCombates.SelectionChanged += (_, _) => ElegirCombate();
        t.Controls.Add(_kCombates);
        _kCombateElegido = new Label { AutoSize = true, Margin = new Padding(3, 7, 9, 3), Font = new Font(Font, FontStyle.Bold) };
        // Solo se cargan los % de vida finales: gana el que termina con más; KO si el que pierde termina en 0.
        _kVidaA = Numero(0, 100, 0, 50);
        _kVidaB = Numero(0, 100, 0, 50);
        _kVidaEtiquetaA = Etiqueta(T("vida final A %", "final life A %"));
        _kVidaEtiquetaB = Etiqueta(T("vida final B %", "final life B %"));
        t.Controls.Add(Renglon(_kCombateElegido, _kVidaEtiquetaA, _kVidaA, _kVidaEtiquetaB, _kVidaB,
            Boton(T("Cargar resultado", "Save result"), CargarResultado), Boton(T("Borrar resultado", "Clear result"), BorrarResultado), Boton(T("Cerrar etapa", "Close stage"), CerrarEtapa)));
        t.Controls.Add(new Label { AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(3, 2, 3, 3), Text = T("Gana el que termina con más vida; si el que pierde queda en 0 %, es KO. Misma vida: empate (solo en etapas por puntos).",
            "The one ending with more life wins; if the loser ends at 0%, it's a KO. Same life: draw (only in points stages).") });
        p.Controls.Add(t);
        return p;
    }

    private TabPage PaginaTabla()
    {
        var p = new TabPage(T("Tabla y campeón", "Standings and champion"));
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 };
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _kPodio = new Label { AutoSize = true, Margin = new Padding(3, 6, 3, 6), Font = new Font(Font.FontFamily, 11f, FontStyle.Bold), MaximumSize = new Size(800, 0) };
        t.Controls.Add(_kPodio);
        _kTabla = GrillaK(("Etapa", "Stage", 60), ("Grupo", "Group", 55), ("Pos", "Pos", 40), ("Nombre", "Name", 130), ("Entrenador", "Trainer", 90),
            ("J", "P", 35), ("G", "W", 35), ("E", "D", 35), ("P", "L", 35), ("KO", "KO", 40), ("KO rec.", "KO taken", 55), ("Vida", "Life", 55), ("Pts", "Pts", 45));
        t.Controls.Add(_kTabla);
        p.Controls.Add(t);
        return p;
    }

    // =====================================================================================
    // Lista y configuración
    // =====================================================================================

    private void AvisarK(string texto) => Avisar(_kAviso, texto);
    private void AvisarI(string texto) => Avisar(_kAvisoInst, texto);
    private void ExitoK(string texto) => Exito(_kAviso, texto);
    private void ExitoI(string texto) => Exito(_kAvisoInst, texto);

    private void CargarListaCompetenciasLiga(string? elegir)
    {
        _kCargando = true;
        _kLista.Items.Clear();
        var archivos = Directory.Exists(_repo.Definiciones) ? Directory.GetFiles(_repo.Definiciones, "*.json") : [];
        var items = new List<ItemCompetencia>();
        foreach (var f in archivos)
        {
            try { items.Add(new ItemCompetencia(f, Competencia.Leer(f).Nombre)); }
            catch { items.Add(new ItemCompetencia(f, T($"{Path.GetFileName(f)} (inválido)", $"{Path.GetFileName(f)} (invalid)"))); }
        }

        foreach (var it in items.OrderBy(x => x.Nombre, StringComparer.CurrentCultureIgnoreCase)) _kLista.Items.Add(it);
        _kCargando = false;
        var idx = elegir == null ? -1 : items.OrderBy(x => x.Nombre, StringComparer.CurrentCultureIgnoreCase).ToList().FindIndex(x => string.Equals(x.Archivo, elegir, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) _kLista.SelectedIndex = idx;
        else if (_kLista.Items.Count > 0) _kLista.SelectedIndex = 0;
        else NuevaCompetenciaLiga();
    }

    private void CargarCompetenciaLiga(string archivo)
    {
        try
        {
            _kComp = Competencia.Leer(archivo);
            _kArchivo = archivo;
        }
        catch (Exception e)
        {
            AvisarK(T($"No se pudo leer {Path.GetFileName(archivo)}: {e.Message}", $"Could not read {Path.GetFileName(archivo)}: {e.Message}"));
            return;
        }

        MostrarConfiguracion();
        AvisarK("");
    }

    private void NuevaCompetenciaLiga()
    {
        _kComp = new Competencia { Nombre = T("Competencia nueva", "New competition"), Etapas = Formatos.Lista[1].Etapas() };
        _kArchivo = null;
        _kCargando = true;
        _kLista.ClearSelected();
        _kCargando = false;
        MostrarConfiguracion();
        ExitoK(T("Competencia nueva: completá la configuración y guardala.", "New competition: fill in the settings and save it."));
        _kNombre.Focus();
        _kNombre.SelectAll();
    }

    private void BorrarCompetenciaLiga()
    {
        if (_kArchivo == null) { CargarListaCompetenciasLiga(null); return; }
        if (!Confirmar("borrar " + _kArchivo, T($"¿Borrar la competencia \"{_kComp?.Nombre}\" con todas sus instancias y resultados?", $"Delete the competition \"{_kComp?.Nombre}\" with all its instances and results?"), _kAviso)) return;
        File.Delete(_kArchivo);
        ArmarKokedex(false);
        _kArchivo = null;
        CargarBoveda();
        CargarListaCompetenciasLiga(null);
    }

    private void MostrarConfiguracion()
    {
        if (_kComp == null) return;
        _kCargando = true;
        _kNombre.Text = _kComp.Nombre;
        Elegir(_kRango, _kComp.Rango);
        _kDescripcion.Text = (_kComp.Descripcion ?? "").ReplaceLineEndings("\r\n");
        _kReqs = _kComp.Requisitos.Select(Copia).ToList();
        MostrarRequisitos();
        _kExportadoDelAnio.Checked = _kComp.ExportadoDelAnio;
        _kMax.Value = Math.Clamp(_kComp.MaxParticipantes, 2, Reglas.MaxParticipantes);
        MostrarEtapas(_kComp.Etapas);
        _kPuntosCampeon.Value = Math.Clamp(_kComp.Puntos.Campeon, 0, 999);
        _kPuntosSub.Value = Math.Clamp(_kComp.Puntos.Subcampeon, 0, 999);
        _kCampeones.Text = TextoCampeones(_kComp);
        _kCargando = false;
        CargarInstancias(null);
    }

    private void MostrarEtapas(List<Etapa> etapas)
    {
        _kEtapas[0].Mostrar(etapas.ElementAtOrDefault(0), etapas.Count < 2);
        _kEtapas[1].Mostrar(etapas.ElementAtOrDefault(1), true);
        _kEtapas[1].Tipo.SelectedIndexChanged -= SegundaEtapaCambio;
        _kEtapas[1].Tipo.SelectedIndexChanged += SegundaEtapaCambio;
    }

    private void SegundaEtapaCambio(object? s, EventArgs e) => _kEtapas[0].Ultima(_kEtapas[1].Leer() == null);

    private static Requisito Copia(Requisito r) => new() { Tipo = r.Tipo, Op = r.Op, Rango = r.Rango, Meses = r.Meses, Stat = r.Stat, Stat2 = r.Stat2, Numero = r.Numero };

    private void MostrarRequisitos()
    {
        _kRequisitos.Items.Clear();
        foreach (var r in _kReqs) _kRequisitos.Items.Add(r.Texto(_kComp) + (r.Incompleto() is { } falta ? T($" (incompleto: {falta})", $" (incomplete: {falta})") : ""));
        if (_kReqs.Count == 0) _kRequisitos.Items.Add(T("(sin requisitos: entra cualquiera)", "(no requirements: anyone can enter)"));
    }

    private void CamposRequisito()
    {
        var tipo = Clave(_kReqTipo);
        foreach (var c in _kReqCampos) c.Visible = false;
        void Ver(params Control[] cs) { foreach (var c in cs) c.Visible = true; }
        var i = Array.IndexOf(_kReqCampos, _kReqStat2);
        switch (tipo)
        {
            case "rango": Ver(_kReqOp, _kReqRango); break;
            case "edad": Ver(_kReqOp, _kReqAnios, _kReqCampos[6], _kReqMeses, _kReqCampos[8]); break;
            case "edadOficial": Ver(_kReqRango); break;
            case "statMasAlto" or "statMasBajo": Ver(_kReqStat); break;
            case "stat" or "difStatResto": Ver(_kReqStat, _kReqOp, _kReqNumero); break;
            case "difStats": Ver(_kReqStat, _kReqCampos[i - 1], _kReqStat2, _kReqOp, _kReqNumero); break;
        }
    }

    private void MostrarRequisito(Requisito r)
    {
        Elegir(_kReqTipo, r.Tipo);
        Elegir(_kReqOp, r.Op ?? ">=");
        Elegir(_kReqRango, r.Rango);
        Elegir(_kReqStat, r.Stat);
        Elegir(_kReqStat2, r.Stat2);
        _kReqAnios.Value = Math.Clamp((r.Meses ?? 0) / 12, 0, 20);
        _kReqMeses.Value = (r.Meses ?? 0) % 12;
        _kReqNumero.Value = Math.Clamp(r.Numero ?? 0, -9999, 9999);
        CamposRequisito();
    }

    private Requisito RequisitoDelEditor()
    {
        var tipo = Clave(_kReqTipo) ?? "rango";
        var r = new Requisito { Tipo = tipo };
        if (tipo is "rango" or "edad" or "stat" or "difStats" or "difStatResto") r.Op = Clave(_kReqOp);
        if (tipo is "rango" or "edadOficial") r.Rango = Clave(_kReqRango);
        if (tipo == "rango" && r.Rango == null) r.Rango = "E";
        if (tipo == "edad") r.Meses = (int)_kReqAnios.Value * 12 + (int)_kReqMeses.Value;
        if (tipo is "statMasAlto" or "statMasBajo" or "stat" or "difStats" or "difStatResto") r.Stat = Clave(_kReqStat);
        if (tipo is "statMasAlto" or "statMasBajo" or "difStats" or "difStatResto" && r.Stat == "total") r.Stat = "vida";
        if (tipo == "difStats") r.Stat2 = Clave(_kReqStat2);
        if (tipo is "stat" or "difStats" or "difStatResto") r.Numero = (int)_kReqNumero.Value;
        return r;
    }

    private void GuardarRequisito(bool reemplazar)
    {
        var r = RequisitoDelEditor();
        if (r.Incompleto() is { } falta) { AvisarK(T($"Requisito incompleto: {falta}.", $"Incomplete requirement: {falta}.")); return; }
        if (reemplazar)
        {
            var i = _kRequisitos.SelectedIndex;
            if (i < 0 || i >= _kReqs.Count) { AvisarK(T("Elegí un requisito de la lista.", "Pick a requirement from the list.")); return; }
            _kReqs[i] = r;
        }
        else _kReqs.Add(r);

        MostrarRequisitos();
        ExitoK(T("Requisito anotado: falta guardar la competencia.", "Requirement noted: the competition still needs saving."));
    }

    private void QuitarRequisito()
    {
        var i = _kRequisitos.SelectedIndex;
        if (i < 0 || i >= _kReqs.Count) { AvisarK(T("Elegí un requisito de la lista.", "Pick a requirement from the list.")); return; }
        _kReqs.RemoveAt(i);
        MostrarRequisitos();
        ExitoK(T("Requisito quitado: falta guardar la competencia.", "Requirement removed: the competition still needs saving."));
    }

    private void GuardarCompetenciaLiga()
    {
        if (_kComp == null) return;
        var nombre = _kNombre.Text.Trim();
        if (nombre == "") { AvisarK(T("Poné el nombre de la competencia.", "Enter the competition name.")); return; }
        var etapas = new[] { _kEtapas[0].Leer(), _kEtapas[1].Leer() }.Where(e => e != null).Select(e => e!).ToList();
        if (Motor.ValidarFormato(etapas) is { } error) { AvisarK(error); return; }
        var enCurso = _kComp.Instancias.Any(i => i.Estado != "inscripcion");
        if (enCurso && System.Text.Json.JsonSerializer.Serialize(etapas, Competencia.Json) != System.Text.Json.JsonSerializer.Serialize(_kComp.Etapas, Competencia.Json))
        {
            AvisarK(T("Hay instancias empezadas o terminadas: el formato no se puede cambiar (volvelas a la inscripción o creá otra competencia).",
                "Some instances have started or finished: the format can't change (send them back to registration or create another competition)."));
            return;
        }

        var archivo = _kArchivo;
        if (archivo == null)
        {
            var id = Competencia.IdDesdeNombre(nombre);
            archivo = Path.Combine(_repo.Definiciones, id + ".json");
            for (var n = 2; File.Exists(archivo); n++) archivo = Path.Combine(_repo.Definiciones, $"{id} {n}.json");
        }

        var repetida = Directory.Exists(_repo.Definiciones) && Directory.GetFiles(_repo.Definiciones, "*.json")
            .Where(f => !string.Equals(f, archivo, StringComparison.OrdinalIgnoreCase))
            .Any(f => { try { return string.Equals(Competencia.Leer(f).Nombre.Trim(), nombre, StringComparison.OrdinalIgnoreCase); } catch { return false; } });
        if (repetida) { AvisarK(T($"Ya hay otra competencia que se llama \"{nombre}\".", $"There's already another competition called \"{nombre}\".")); return; }

        _kComp.Nombre = nombre;
        _kComp.Rango = Clave(_kRango);
        _kComp.Descripcion = _kDescripcion.Text.Trim() is { Length: > 0 } d ? d.ReplaceLineEndings("\n") : null;
        _kComp.Requisitos = _kReqs.Select(Copia).ToList();
        _kComp.ExportadoDelAnio = _kExportadoDelAnio.Checked;
        _kComp.MaxParticipantes = (int)_kMax.Value;
        _kComp.Etapas = etapas;
        _kComp.Puntos = new PuntosOtorgados { Campeon = (int)_kPuntosCampeon.Value, Subcampeon = (int)_kPuntosSub.Value };
        _kComp.Guardar(archivo);
        _kArchivo = archivo;
        ArmarKokedex(false);
        CargarListaCompetenciasLiga(archivo);
        ExitoK(T($"Guardada \"{nombre}\". Si cambiaste los requisitos, revalidá los inscriptos de cada instancia.", $"Saved \"{nombre}\". If you changed the requirements, revalidate each instance's entrants.") +
                T(" Subila con la pestaña \"Subir a GitHub\".", " Upload it with the \"Upload to GitHub\" tab."));
    }

    /// <summary>Guarda lo de las instancias (la configuración queda como estaba guardada).</summary>
    private bool GuardarInstancias()
    {
        if (_kComp == null) return false;
        if (_kArchivo == null) { AvisarI(T("Primero guardá la competencia.", "Save the competition first.")); return false; }
        try
        {
            // La configuración del disco: lo que esté sin guardar en los controles no se mezcla.
            var enDisco = File.Exists(_kArchivo) ? Competencia.Leer(_kArchivo) : _kComp;
            enDisco.Instancias = _kComp.Instancias;
            enDisco.Campeones = _kComp.Campeones;
            enDisco.Guardar(_kArchivo);
            ArmarKokedex(false, _kAvisoInst);
            return true;
        }
        catch (Exception e)
        {
            AvisarI(T("No se pudo guardar: ", "Could not save: ") + e.Message);
            return false;
        }
    }

    // =====================================================================================
    // Bóveda → fichas
    // =====================================================================================

    private void CargarFichas()
    {
        _kFichas = new Dictionary<string, (Ficha, MonstruoGuardado, string)>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in _repo.LeerRivales(_repo.Boveda))
        {
            if (r.Datos["crudo"] == null) continue;
            var id = Repo.IdDe(r);
            MonstruoGuardado m;
            try { m = MonstruoGuardado.DeJson(r.Datos, (string?)r.Datos["origen"] ?? "", id); }
            catch { continue; }
            if (m.Crudo.Length != MonstruoGuardado.Tamano) continue;
            var origen = (string?)r.Datos["origen"] ?? "";
            var stats = new Dictionary<string, int>();
            for (var k = 0; k < Stats.Claves.Length; k++) stats[Stats.Claves[k]] = BitConverter.ToUInt16(m.Crudo, 8 + 0x08 + k * 2);
            var f = new Ficha
            {
                Id = id, Nombre = m.Nombre, Version = r.Version, Entrenador = r.Entrenador is { Length: > 0 } e ? e : null, Principal = m.Principal, Sub = m.Sub, Raza = m.Raza,
                Rango = m.Rango, EdadMeses = m.EdadMeses, Stats = stats,
                // El año del exportado: el metadato "anio" (exportados nuevos) o, en los guardados antes, la fecha del origen.
                AnioExportado = (int?)r.Datos["anio"] ?? Reglas.AnioDeOrigen(origen)
            };
            _kFichas[id] = (f, m, origen);
        }
    }

    private Ficha? FichaDe(string id) => _kFichas.TryGetValue(id, out var x) ? x.Ficha : null;

    private Func<Ficha, string, int?> TopeEdad()
    {
        var limites = new LimitesEdad(_repo.Raiz);
        return (f, rango) => limites.Tope(f.Principal, f.Sub, rango);
    }

    private void MostrarBovedaK()
    {
        if (_kBoveda == null) return;
        var filtro = _kFiltro.Text.Trim();
        var inst = InstanciaElegida;
        var inscriptos = inst == null ? [] : inst.Participantes.Concat(inst.Descalificados).Select(p => p.Boveda).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _kBoveda.Rows.Clear();
        foreach (var (id, (f, m, origen)) in _kFichas.OrderBy(x => x.Value.Ficha.Nombre, StringComparer.CurrentCultureIgnoreCase))
        {
            if (inscriptos.Contains(id)) continue;
            if (filtro != "" && !$"{f.Nombre} {f.Entrenador} {f.Raza}".Contains(filtro, StringComparison.CurrentCultureIgnoreCase)) continue;
            var i = _kBoveda.Rows.Add(f.Version == "" ? f.Nombre : $"{f.Nombre} ({f.Version})", f.Entrenador, f.Raza, f.Rango, m.Edad, f.Total, f.AnioExportado?.ToString() ?? "–", origen);
            _kBoveda.Rows[i].Tag = id;
            if (inst != null && f.AnioExportado != inst.Anio && _kComp?.ExportadoDelAnio == true) _kBoveda.Rows[i].DefaultCellStyle.ForeColor = Color.Gray;
        }
    }

    // =====================================================================================
    // Instancias
    // =====================================================================================

    private void CargarInstancias(int? anio)
    {
        _kCargando = true;
        _kInstancias.Items.Clear();
        foreach (var i in (_kComp?.Instancias ?? []).OrderByDescending(i => i.Anio)) _kInstancias.Items.Add(new ItemInstancia(i));
        _kCargando = false;
        var idx = anio == null ? -1 : _kInstancias.Items.Cast<ItemInstancia>().ToList().FindIndex(x => x.Instancia.Anio == anio);
        if (idx < 0 && _kInstancias.Items.Count > 0) idx = 0;
        if (idx >= 0) _kInstancias.SelectedIndex = idx;
        else MostrarInstancia();
        var max = _kComp?.Instancias.Count > 0 ? _kComp.Instancias.Max(i => i.Anio) + 1 : 1000;
        _kAnioNuevo.Value = Math.Clamp(max, _kAnioNuevo.Minimum, _kAnioNuevo.Maximum);
    }

    private void NuevaInstancia()
    {
        if (_kComp == null) return;
        if (_kArchivo == null) { AvisarI(T("Primero guardá la competencia.", "Save the competition first.")); return; }
        var anio = (int)_kAnioNuevo.Value;
        if (_kComp.Instancia(anio) != null) { AvisarI(T($"Ya hay una instancia {anio}.", $"There's already a {anio} instance.")); return; }
        _kComp.Instancias.Add(new Instancia { Anio = anio });
        if (!GuardarInstancias()) { _kComp.Instancias.RemoveAll(i => i.Anio == anio); return; }
        CargarInstancias(anio);
        _kTabsInst.SelectedIndex = 2;
        ExitoI(T($"Instancia {anio} creada: inscribí participantes desde la bóveda.", $"Instance {anio} created: register participants from the vault."));
    }

    private void BorrarInstancia()
    {
        if (_kComp == null || InstanciaElegida is not { } inst) return;
        if (!Confirmar($"borrar {_kArchivo} {inst.Anio}", T($"¿Borrar la instancia {inst.Anio} de \"{_kComp.Nombre}\" con sus participantes y resultados?", $"Delete the {inst.Anio} instance of \"{_kComp.Nombre}\" with its participants and results?"), _kAvisoInst)) return;
        _kComp.Instancias.Remove(inst);
        _kComp.Campeones.RemoveAll(k => k.Anio == inst.Anio);
        GuardarInstancias();
        CargarBoveda();
        CargarInstancias(null);
        MostrarConfiguracionCampeones();
    }

    /// <summary>
    ///     Campeones históricos, uno por renglón; si la competencia le da puntos al subcampeón, también el subcampeón
    ///     ("1005: Scary (Martin) — subcampeón: Ojo (Gero)").
    /// </summary>
    private static string TextoCampeones(Competencia c)
    {
        static string Quien(string nombre, string? entrenador) => $"{nombre}{(entrenador is { Length: > 0 } e ? $" ({e})" : "")}";
        if (c.Campeones.Count == 0) return T("todavía ninguno", "none yet");
        return string.Join("\n", c.Campeones.OrderByDescending(k => k.Anio).Select(k => $"{k.Anio}: {Quien(k.Nombre, k.Entrenador)}" +
            (c.Puntos.Subcampeon > 0 && k.Subcampeon != null ? T($" — subcampeón: {Quien(k.Subcampeon.Nombre, k.Subcampeon.Entrenador)}", $" — runner-up: {Quien(k.Subcampeon.Nombre, k.Subcampeon.Entrenador)}") : "")));
    }

    private void MostrarConfiguracionCampeones()
    {
        if (_kComp == null) return;
        _kCampeones.Text = TextoCampeones(_kComp);
    }

    private void MostrarInstancia()
    {
        var inst = InstanciaElegida;
        _kCargando = true;
        _kFechaSi.Checked = inst?.FechaReal != null;
        _kFecha.Enabled = _kFechaSi.Checked;
        if (inst?.FechaReal != null && DateTime.TryParse(inst.FechaReal, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d)) _kFecha.Value = d;
        Elegir(_kRanura, inst?.Ranura?.ToString());
        _kEstado.Text = inst == null ? "" : Instancia.NombreEstado(inst.Estado);
        _kCargando = false;
        AvisarI("");
        MostrarInscriptos();
        MostrarBovedaK();
        CargarEtapasVer();
        MostrarTabla();
    }

    private void RefrescarInstancia()
    {
        var anio = InstanciaElegida?.Anio;
        CargarInstancias(anio);
        MostrarConfiguracionCampeones();
    }

    private void GuardarFecha()
    {
        if (InstanciaElegida is not { } inst) return;
        inst.FechaReal = _kFechaSi.Checked ? _kFecha.Value.ToString("yyyy-MM-dd") : null;
        if (GuardarInstancias())
        {
            var i = _kInstancias.SelectedIndex;
            _kCargando = true;
            _kInstancias.Items[i] = new ItemInstancia(inst);
            _kInstancias.SelectedIndex = i;
            _kCargando = false;
        }
    }

    private void MostrarInscriptos()
    {
        var inst = InstanciaElegida;
        _kParticipantes.Rows.Clear();
        _kDescalificados.Rows.Clear();
        var max = _kComp == null ? Reglas.MaxParticipantes : Math.Min(_kComp.MaxParticipantes, Reglas.MaxParticipantes);
        _kTabsInst.TabPages[0].Text = T($"Participantes ({inst?.Participantes.Count ?? 0}/{max})", $"Participants ({inst?.Participantes.Count ?? 0}/{max})");
        _kTabsInst.TabPages[1].Text = T($"Descalificados ({inst?.Descalificados.Count ?? 0})", $"Disqualified ({inst?.Descalificados.Count ?? 0})");
        if (inst == null) return;
        foreach (var p in inst.Participantes)
        {
            var x = _kFichas.TryGetValue(p.Boveda, out var v) ? v : default;
            var i = _kParticipantes.Rows.Add(p.Nombre, p.Entrenador, p.Raza, x.Ficha?.Rango, x.Monstruo?.Edad, x.Ficha?.Total, x.Ficha?.AnioExportado?.ToString() ?? "–", p.Boveda, p.Excepcion);
            _kParticipantes.Rows[i].Tag = p;
            if (x.Ficha == null) _kParticipantes.Rows[i].DefaultCellStyle.ForeColor = Color.DarkRed;
        }

        foreach (var p in inst.Descalificados)
        {
            var i = _kDescalificados.Rows.Add(p.Nombre, p.Entrenador, p.Raza, p.Motivo);
            _kDescalificados.Rows[i].Tag = p;
        }
    }

    private void InscribirElegidos()
    {
        if (_kComp == null || InstanciaElegida is not { } inst) { AvisarI(T("Elegí una instancia (o creá una).", "Pick an instance (or create one).")); return; }
        var ids = _kBoveda.SelectedRows.Cast<DataGridViewRow>().OrderBy(r => r.Index).Select(r => r.Tag as string).Where(x => x != null).Select(x => x!).ToList();
        if (ids.Count == 0) { AvisarI(T("Elegí uno o más monstruos de la bóveda.", "Pick one or more monsters from the vault.")); return; }
        var tope = TopeEdad();
        var avisos = new List<string>();
        var todosEntraron = true;
        foreach (var id in ids)
            if (FichaDe(id) is { } f)
            {
                var (participa, aviso) = Reglas.Inscribir(_kComp, inst, f, tope, FichaDe);
                avisos.Add(aviso);
                todosEntraron &= participa;
            }
        if (!GuardarInstancias()) return;
        CargarBoveda();
        MostrarInscriptos();
        MostrarBovedaK();
        Avisar(_kAvisoInst, todosEntraron, string.Join(" ", avisos));
    }

    private void OtorgarExcepcion()
    {
        if (_kComp == null || InstanciaElegida is not { } inst || _kDescalificados.CurrentRow?.Tag is not Inscripto p)
        {
            AvisarI(T("Elegí un descalificado de la lista.", "Pick a disqualified one from the list."));
            return;
        }

        var (ok, aviso) = Reglas.OtorgarExcepcion(_kComp, inst, p, _kExcepcion.Text);
        if (!ok) { AvisarI(aviso); return; }
        if (!GuardarInstancias()) return;
        _kExcepcion.Text = "";
        MostrarInscriptos();
        MostrarBovedaK();
        ExitoI(aviso);
    }

    private void QuitarInscripto(DataGridView g)
    {
        if (InstanciaElegida is not { } inst || g.CurrentRow?.Tag is not Inscripto p) { AvisarI(T("Elegí uno de la lista.", "Pick one from the list.")); return; }
        if (inst.Estado != "inscripcion") { AvisarI(T("La instancia ya empezó: volvela a la inscripción para cambiar los participantes.", "The instance has started: send it back to registration to change the participants.")); return; }
        inst.Participantes.Remove(p);
        inst.Descalificados.Remove(p);
        if (!GuardarInstancias()) return;
        CargarBoveda();
        MostrarInscriptos();
        MostrarBovedaK();
        ExitoI(T($"{p.Nombre} quitado.", $"{p.Nombre} removed."));
    }

    private void RevalidarInstancia()
    {
        if (_kComp == null || InstanciaElegida is not { } inst) return;
        CargarFichas();
        var msg = Reglas.Revalidar(_kComp, inst, TopeEdad(), FichaDe);
        if (!GuardarInstancias()) return;
        MostrarInscriptos();
        MostrarBovedaK();
        ExitoI(msg);
    }

    private void IniciarInstancia()
    {
        if (_kComp == null || InstanciaElegida is not { } inst) return;
        if (_kArchivo == null) { AvisarI(T("Primero guardá la competencia.", "Save the competition first.")); return; }
        // Se juega con la configuración guardada.
        var guardada = Competencia.Leer(_kArchivo);
        _kComp.Etapas = guardada.Etapas;
        if (Motor.Iniciar(_kComp, inst, _kAzar, FichaDe) is { } error) { AvisarI(error); return; }
        if (!GuardarInstancias()) return;
        RefrescarInstancia();
        _kTabsInst.SelectedIndex = 3;
        ExitoI(T("Sorteo hecho. Cargá los resultados en Combates.", "Draw done. Enter the results in Fights."));
    }

    private void ReiniciarInstancia()
    {
        if (_kComp == null || InstanciaElegida is not { } inst || inst.Estado == "inscripcion") return;
        if (!Confirmar($"reiniciar {_kArchivo} {inst.Anio}", T($"¿Volver {_kComp.Nombre} {inst.Anio} a la inscripción? Se borran el sorteo y todos los resultados.", $"Send {_kComp.Nombre} {inst.Anio} back to registration? The draw and all results are deleted."), _kAvisoInst)) return;
        Motor.Reiniciar(_kComp, inst);
        if (!GuardarInstancias()) return;
        RefrescarInstancia();
        ExitoI(T("Volvió a la inscripción.", "Back to registration."));
    }

    /// <summary>Arma competenciaNN.json con los participantes, para jugar los combates en el modo VS.</summary>
    private void ArmarRanura()
    {
        if (_kComp == null || InstanciaElegida is not { } inst) return;
        if (Clave(_kRanura) is not { } r || !int.TryParse(r, out var ranura)) { AvisarI(T("Elegí una ranura (8 a 14).", "Pick a slot (8 to 14).")); return; }
        if (inst.Participantes.Count == 0) { AvisarI(T("La instancia no tiene participantes.", "The instance has no participants.")); return; }
        var nombre = $"{_kComp.Nombre} {inst.Anio}";
        var archivo = ArchivoDeRanura(ranura);
        if (File.Exists(archivo))
        {
            try
            {
                var otra = (string?)JsonNode.Parse(File.ReadAllText(archivo))?["nombre"] ?? "";
                if (!MismaCompetencia(otra, nombre) && inst.Ranura != ranura)
                {
                    AvisarI(T($"La ranura {ranura} tiene \"{otra}\": elegí otra o liberala en la pestaña Ranuras VS.", $"Slot {ranura} holds \"{otra}\": pick another or free it in the VS slots tab."));
                    return;
                }
            }
            catch
            {
                // archivo inválido: se pisa
            }
        }

        var o = new JsonObject { ["nombre"] = nombre, ["grabacion"] = 1, ["entrenador"] = "Kokemon" };
        if (_kComp.Rango != null) o["rango"] = _kComp.Rango;
        if (_kComp.Requisitos.Count > 0) o["reglas"] = string.Join("\n", _kComp.Requisitos.Select(x => x.Texto(_kComp)));
        o["participantes"] = new JsonArray(inst.Participantes.Select(p => (JsonNode)new JsonObject { [MRDX.Custom.Leagues.Boveda.Campo] = p.Boveda }).ToArray());
        Directory.CreateDirectory(_repo.Competencias);
        Escribir(archivo, o);
        foreach (var otra in _kComp.Instancias.Where(x => x != inst && x.Ranura == ranura)) otra.Ranura = null;
        inst.Ranura = ranura;
        GuardarInstancias();
        CargarBoveda();
        CargarListaCompetencias(ranura);
        ExitoI(T($"Ranura {ranura} armada con {inst.Participantes.Count} participantes. Subila con \"Subir a GitHub\"; en el juego aparece después del primer guardado de la sesión.",
            $"Slot {ranura} built with {inst.Participantes.Count} participants. Upload it with \"Upload to GitHub\"; in the game it shows up after the session's first save."));
    }

    // =====================================================================================
    // Combates y tabla
    // =====================================================================================

    private string NombreDe(Instancia inst, string? id) =>
        id == null ? T("(vacío)", "(empty)") : inst.Participante(id) is { } p ? (p.Entrenador is { Length: > 0 } e ? $"{p.Nombre} ({e})" : p.Nombre) : id;

    private void CargarEtapasVer()
    {
        _kCargando = true;
        _kEtapaVer.Items.Clear();
        var inst = InstanciaElegida;
        if (inst != null && _kComp != null)
            for (var i = 0; i < inst.Etapas.Count; i++)
                _kEtapaVer.Items.Add($"{i + 1}. {Etapa.NombreTipo(_kComp.Etapas.ElementAtOrDefault(i)?.Tipo ?? "")}{(inst.Etapas[i].Terminada ? T(" (cerrada)", " (closed)") : "")}");
        if (_kEtapaVer.Items.Count > 0) _kEtapaVer.SelectedIndex = _kEtapaVer.Items.Count - 1;
        _kCargando = false;
        MostrarCombates();
    }

    private void MostrarCombates(int? elegirRonda = null, int? elegirCombate = null)
    {
        var antes = _kCargando;
        _kCargando = true; // vaciar la grilla dispara SelectionChanged con filas viejas
        _kCombates.Rows.Clear();
        _kCargando = antes;
        var inst = InstanciaElegida;
        var e = _kEtapaVer.SelectedIndex;
        if (inst == null || _kComp == null || e < 0 || e >= inst.Etapas.Count)
        {
            _kCombateElegido.Text = inst?.Estado == "inscripcion" ? T("Todavía no se sorteó.", "Not drawn yet.") : "";
            return;
        }

        var ej = inst.Etapas[e];
        var cfg = _kComp.Etapas[e];
        var siguiente = -1;
        for (var r = 0; r < ej.Rondas.Count; r++)
        for (var k = 0; k < ej.Rondas[r].Count; k++)
        {
            var x = ej.Rondas[r][k];
            var res = x.Vacio ? T($"pasa {NombreDe(inst, x.IdGanador)} (sin rival)", $"{NombreDe(inst, x.IdGanador)} goes through (no opponent)")
                : x.Ganador == null ? T("por jugar", "to play")
                : x.Ganador == "empate" ? T($"empate ({x.VidaA}% / {x.VidaB}%)", $"draw ({x.VidaA}% / {x.VidaB}%)")
                : T($"gana {NombreDe(inst, x.IdGanador)}{(x.Ko ? " por KO" : "")} ({x.VidaA}% / {x.VidaB}%)", $"{NombreDe(inst, x.IdGanador)} wins{(x.Ko ? " by KO" : "")} ({x.VidaA}% / {x.VidaB}%)");
            var grupo = cfg.Tipo == "grupos" ? ((char)('A' + x.Grupo)).ToString() : "";
            var i = _kCombates.Rows.Add(NombreRonda(cfg, ej, r), grupo, NombreDe(inst, x.A), NombreDe(inst, x.B), res);
            _kCombates.Rows[i].Tag = (e, r, k);
            if (x.Jugado) _kCombates.Rows[i].DefaultCellStyle.ForeColor = Color.DimGray;
            else if (siguiente < 0) siguiente = i;
            if (elegirRonda == r && elegirCombate == k && siguiente < 0) siguiente = i;
        }

        if (ej.Rondas.Count == 0)
            _kCombateElegido.Text = T("Esta etapa no tuvo combates (todos entraron directo).", "This stage had no fights (everyone went straight in).");
        var fila = siguiente >= 0 ? siguiente : _kCombates.Rows.Count - 1;
        if (fila >= 0)
        {
            _kCombates.ClearSelection();
            _kCombates.Rows[fila].Selected = true;
            _kCombates.CurrentCell = _kCombates.Rows[fila].Cells[0];
        }

        ElegirCombate();
    }

    private static string NombreRonda(Etapa cfg, EtapaJugada ej, int r)
    {
        if (cfg.Tipo == "eliminatoria")
        {
            var tam = ej.Grupos.ElementAtOrDefault(0)?.Count ?? 0;
            var quedan = tam >> r; // participantes al empezar la ronda
            return quedan switch
            {
                2 => T("Final", "Final"), 4 => T("Semifinal", "Semifinal"), 8 => T("Cuartos", "Quarterfinal"), 16 => T("Octavos", "Round of 16"),
                _ => T($"Ronda {r + 1}", $"Round {r + 1}")
            };
        }

        return cfg.Tipo == "preliminar" ? T($"Jornada {r + 1}", $"Matchday {r + 1}") : T($"Jornada {r + 1}", $"Matchday {r + 1}");
    }

    private void ElegirCombate()
    {
        if (_kCargando || InstanciaElegida is not { } inst || _kCombates.CurrentRow?.Tag is not ValueTuple<int, int, int> pos) return;
        var (e, r, k) = pos;
        // Al vaciar la grilla (por ejemplo, al volver a la inscripción) la fila elegida puede ser de un sorteo que ya no está.
        if (e >= inst.Etapas.Count || r >= inst.Etapas[e].Rondas.Count || k >= inst.Etapas[e].Rondas[r].Count) return;
        var x = inst.Etapas[e].Rondas[r][k];
        _kCombateElegido.Text = x.Vacio ? T("Sin rival: pasa solo.", "No opponent: goes through alone.") : $"{NombreDe(inst, x.A)}  vs  {NombreDe(inst, x.B)}";
        _kVidaEtiquetaA.Text = T($"vida final {inst.Participante(x.A)?.Nombre ?? "A"} %", $"final life {inst.Participante(x.A)?.Nombre ?? "A"} %");
        _kVidaEtiquetaB.Text = T($"vida final {inst.Participante(x.B)?.Nombre ?? "B"} %", $"final life {inst.Participante(x.B)?.Nombre ?? "B"} %");
        _kVidaA.Value = x.VidaA ?? 0;
        _kVidaB.Value = x.VidaB ?? 0;
    }

    private void CargarResultado()
    {
        if (_kComp == null || InstanciaElegida is not { } inst || _kCombates.CurrentRow?.Tag is not ValueTuple<int, int, int> pos) { AvisarI(T("Elegí un combate.", "Pick a fight.")); return; }
        var (e, r, k) = pos;
        int va = (int)_kVidaA.Value, vb = (int)_kVidaB.Value;
        var (g, ko) = Motor.DeVida(va, vb);
        if (Motor.QueSeDescarta(_kComp, inst, e, r, k, g, ko, va, vb) is { } descarta
            && !Confirmar($"resultado {_kArchivo} {inst.Anio} {e} {r} {k} {va} {vb}", descarta, _kAvisoInst)) return;
        var rondasAntes = inst.Etapas[e].Rondas.Count;
        if (Motor.ResultadoPorVida(_kComp, inst, e, r, k, va, vb, _kAzar, FichaDe, deshacer: true) is { } error) { AvisarI(error); return; }
        if (!GuardarInstancias()) return;
        var x = inst.Etapas[e].Rondas[r][k];
        var aviso = x.Ganador == "empate" ? T($"Resultado cargado: empate ({x.VidaA}% / {x.VidaB}%).", $"Result saved: draw ({x.VidaA}% / {x.VidaB}%).")
            : T($"Resultado cargado: gana {NombreDe(inst, x.IdGanador)}{(x.Ko ? " por KO" : "")}.", $"Result saved: {NombreDe(inst, x.IdGanador)} wins{(x.Ko ? " by KO" : "")}.");
        if (inst.Etapas[e].Rondas.Count > rondasAntes) aviso += T(" Se armó la ronda siguiente.", " The next round was built.");
        if (Motor.EtapaCompleta(_kComp.Etapas[e], inst.Etapas[e]))
            aviso += T(" La etapa está completa: revisá los resultados y tocá \"Cerrar etapa\".", " The stage is complete: check the results and press \"Close stage\".");
        MostrarCombates(r, k);
        MostrarTabla();
        ExitoI(aviso);
    }

    private void BorrarResultado()
    {
        if (_kComp == null || InstanciaElegida is not { } inst || _kCombates.CurrentRow?.Tag is not ValueTuple<int, int, int> pos) return;
        var (e, r, k) = pos;
        if (Motor.QueSeDescarta(_kComp, inst, e, r, k, null, false, null, null) is { } descarta
            && !Confirmar($"borrar resultado {_kArchivo} {inst.Anio} {e} {r} {k}", descarta, _kAvisoInst)) return;
        if (Motor.Resultado(_kComp, inst, e, r, k, null, false, null, null, _kAzar, FichaDe, deshacer: true) is { } error) { AvisarI(error); return; }
        if (!GuardarInstancias()) return;
        MostrarCombates(r, k);
        MostrarTabla();
        ExitoI(T("Resultado borrado.", "Result cleared."));
    }

    /// <summary>Cerrar la etapa es una acción: fija quiénes pasaron y sortea la siguiente (o da el campeón). Después no se edita.</summary>
    private void CerrarEtapa()
    {
        if (_kComp == null || InstanciaElegida is not { } inst) return;
        if (inst.Estado != "enCurso" || inst.Etapas.Count == 0) { AvisarI(T("No hay una etapa en curso.", "There is no stage in progress.")); return; }
        var e = inst.Etapas.Count - 1;
        if (!Motor.EtapaCompleta(_kComp.Etapas[e], inst.Etapas[e])) { AvisarI(T("Faltan combates por jugar en esta etapa.", "There are fights left to play in this stage.")); return; }
        var ultima = e == _kComp.Etapas.Count - 1;
        if (!Confirmar($"cerrar {_kArchivo} {inst.Anio} {e}",
                ultima ? T($"¿Cerrar la etapa {e + 1} y terminar {_kComp.Nombre} {inst.Anio}? Después no se pueden editar sus resultados.", $"Close stage {e + 1} and finish {_kComp.Nombre} {inst.Anio}? Its results can't be edited afterwards.")
                    : T($"¿Cerrar la etapa {e + 1} y sortear la siguiente? Después no se pueden editar sus resultados.", $"Close stage {e + 1} and draw the next one? Its results can't be edited afterwards."),
                _kAvisoInst)) return;
        if (Motor.CerrarEtapa(_kComp, inst, _kAzar, FichaDe) is { } error) { AvisarI(error); return; }
        if (!GuardarInstancias()) return;
        if (inst.Estado == "terminada")
        {
            RefrescarInstancia();
            _kTabsInst.SelectedIndex = 4;
            ExitoI(T($"¡Terminó! Campeón: {NombreDe(inst, inst.Campeon)}. Subcampeón: {NombreDe(inst, inst.Subcampeon)}.",
                $"It's over! Champion: {NombreDe(inst, inst.Campeon)}. Runner-up: {NombreDe(inst, inst.Subcampeon)}."));
            return;
        }

        CargarEtapasVer();
        MostrarTabla();
        ExitoI(T($"Etapa {e + 1} cerrada: se sorteó la etapa {e + 2}.", $"Stage {e + 1} closed: stage {e + 2} was drawn."));
    }

    private void MostrarTabla()
    {
        _kTabla.Rows.Clear();
        var inst = InstanciaElegida;
        if (inst == null || _kComp == null) { _kPodio.Text = ""; return; }
        _kPodio.Text = inst.Estado == "terminada"
            ? T($"🏆 Campeón: {NombreDe(inst, inst.Campeon)}    🥈 Subcampeón: {NombreDe(inst, inst.Subcampeon)}", $"🏆 Champion: {NombreDe(inst, inst.Campeon)}    🥈 Runner-up: {NombreDe(inst, inst.Subcampeon)}")
            : inst.Estado == "enCurso" ? T("En curso.", "In progress.") : T("Todavía no empezó.", "Not started yet.");
        for (var e = 0; e < inst.Etapas.Count; e++)
        {
            var cfg = _kComp.Etapas.ElementAtOrDefault(e);
            if (cfg?.PorPuntos != true) continue;
            var ej = inst.Etapas[e];
            for (var g = 0; g < ej.Grupos.Count; g++)
            {
                var pos = 1;
                foreach (var f in Motor.Tabla(cfg, ej, g))
                {
                    var p = inst.Participante(f.Id);
                    var i = _kTabla.Rows.Add(e + 1, cfg.Tipo == "grupos" ? ((char)('A' + g)).ToString() : "", pos, p?.Nombre ?? f.Id, p?.Entrenador, f.Jugados, f.Ganados, f.Empatados, f.Perdidos, f.Kos, f.KosRecibidos, f.DifVida, f.Puntos);
                    if (ej.Clasificados?.Contains(f.Id) == true && e < _kComp.Etapas.Count - 1) _kTabla.Rows[i].DefaultCellStyle.BackColor = Color.Honeydew;
                    pos++;
                }
            }
        }
    }
}
