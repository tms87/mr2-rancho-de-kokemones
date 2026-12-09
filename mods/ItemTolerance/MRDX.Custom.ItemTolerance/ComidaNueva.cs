using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MRDX.Base.Mod.Interfaces;
using Reloaded.Hooks.Definitions;
using Reloaded.Hooks.Definitions.Enums;
using Reloaded.Universal.Redirector.Interfaces;

namespace MRDX.Custom.ItemTolerance;

/// <summary>Una comida nueva del menú del mes, sobre un número de objeto que el juego no usa.</summary>
public sealed record Comida(
    uint Id, // objeto que la representa: 62, 40 o 66 (los únicos sin nombre en el juego)
    string Nombre,
    string Titulo,
    string[] Texto,
    int Precio,
    int Modelo, // número del objeto cuyo modelo 3D se usa (o el archivo propio en la carpeta Modelos del mod)
    (int Estres, int Miedo, int Mimo)[] PorGusto, // por gusto: normal, le gusta, no le gusta
    int Forma,
    int Cansancio = 0,
    Especial Especial = Especial.Ninguno);

/// <summary>Objeto del juego con nombre y descripción nuevos (el resto del objeto sigue igual).</summary>
public sealed record Renombre(uint Id, string Nombre, string Titulo, string[] Texto);

/// <summary>Lo que hace una comida nueva además de sus valores fijos.</summary>
public enum Especial
{
    Ninguno,

    /// <summary>Green Tea: suma 1 a la racha (tope 10) y tira para desintoxicar con 15 % por punto (máx. 75 %).</summary>
    Te,

    /// <summary>Chicken: baja 1 la tolerancia de la Nuts Oil; con racha del té de 2 o menos, la mantiene y tira.</summary>
    Pollo
}

/// <summary>
///     Comidas nuevas en el menú de la comida del mes, en todas las ranuras.
///     El menú reconoce cada comida por su número de objeto (nombre, modelo, precio y el aviso de "cambió la
///     selección"), así que cada comida nueva usa uno propio de los que el juego no usa: #62 (una comida descartada),
///     #40 (una droga de entrenamiento descartada) y #66 (un objeto de uso descartado). Probado: repetir un número en
///     la ruleta hace que el menú se refresque en cada cuadro y se cuelgue; números de 0xB2 en adelante cortan la
///     lista; y números de otros objetos muestran esos objetos.
///     - Lista: el menú guarda las comidas como números de objeto (obj+0x60: 0, 3, 1, 4, 2, 5, fin = 0xB2) y se la
///       pasa a la ruleta (0x455FB0) al abrir el menú y al volver a él (0x4E7B3D, 0x4E7D58). El mod pasa una lista
///       propia con las comidas nuevas al final.
///     - Nombre y descripción: el menú muestra el mensaje 0x151 + 2·objeto, que sale de la copia de los nombres de
///       objetos dentro de msg_farm_en.obj (desde el texto 336); item_msg_en.obj tiene la general (desde el 0). Los
///       textos nuevos se agregan al final de cada archivo (los del juego comparten bytes; no se reacomoda nada) y el
///       redirector de Reloaded sirve las copias.
///     - Modelo: item\itm\item_XX.itm (XX = objeto en hexadecimal), redirigido a una copia del modelo elegido.
///     - Precio y tipo: se escriben en la tabla de objetos en memoria (compra; tipo = comida). El menú mostraba el
///       precio de Potato para cualquier número de 6 en adelante (0x4E7BB5: cmp eax,6 / jae); pasa a hacerlo solo con
///       el 6 ("nada elegido todavía").
///     - Efectos propios del objeto (el juego los aplica al comer, como la forma de cada comida): se ponen en 0; los
///       pone el mod.
///     - Al confirmar (0x4E7FC9, antes de llamar a 0x4BEB50 con ecx = comida, edx = gusto): el juego aplica una
///       comida base (Potato, "le gusta"); el mod pone los valores fijos de la comida nueva descontando esa fila, y lo
///       especial de cada una (racha del Green Tea, tolerancia de la Nuts Oil con Chicken).
/// </summary>
public unsafe partial class Mod
{
    private const uint MenuAbrirVa = 0x4E7B3D, MenuVolverVa = 0x4E7D58, PrecioMenuVa = 0x4E7BB8;
    private const uint ConfirmarVa = 0x4E7FC9;
    private const int DeTablaAEfectos = 0x590; // item_dat.bin: tabla en 0x314, efectos en 0x8A4
    private const byte TipoComida = 0x08;

    // Racha del Green Tea ("acostumbramiento antifatiga a la inversa"): cada mes que lo come suma 1, hasta 10; cada mes sin comerlo
    // (ni mantenerla con Chicken) baja 1. Al comerlo tira para bajar 1 de intoxicación: 15 % por punto, con tope de 75 % (desde racha 5). Como el acostumbramiento antifatiga, la racha sigue
    // juntando hasta 10 aunque la chance ya no suba: aguanta más meses sin té antes de bajar del 75 %.
    private const int ChancePorRacha = 15, ChanceMaxima = 75, RachaMaxima = 10, RachaPollo = 2;
    private const string ClaveTe = "Green Tea";

    // Tolerancia de la Nuts Oil que baja cada comida (la Meat del juego también).
    private const uint Fish = 1, Meat = 2;
    private const int ToleranciaMeat = 2, ToleranciaPollo = 1, RachaPescado = 1;

    // Gusto (como 0x4E8440): 0 normal, 1 le gusta, 2 no le gusta. Primero el del monstruo (objeto que le gusta o no
    // en +0x106 / +0x108 de su ficha: la comida o el objeto de su modelo); si no, el de su raza (GustosRaza; la
    // tabla del juego en [0x76E290], 2 bits por comida y raza, no tiene lugar para las nuevas).

    private static readonly string[] NombreGusto = ["normal", "le gusta", "no le gusta"];

    // El juego aplica la fila de una comida base con el gusto que se le pasa (así el monstruo reacciona según el
    // gusto). Por gusto, una fila chica: normal Milk (-2, 0, +1), le gusta Potato (0, +2, +1), no le gusta
    // Meat (0, +1, +1). El mod la lee de la tabla y la descuenta.
    private static readonly uint[] ComidaBasePorGusto = [3, 0, 2];
    private const int DeTablaAComidas = 0x122C; // filas (estrés, miedo, mimo): comida x 3 (le gusta, normal, no le gusta)

    // Filas de las comidas del juego que cambia el Rancho (comida, gusto, estrés, miedo, mimo); gusto como el juego:
    // 0 normal, 1 le gusta, 2 no le gusta. Se escriben en la tabla en memoria cada vez que se abre el menú.
    private const uint Potato = 0, CupJelly = 4, Tablets = 5;
    private static readonly (uint Comida, int Gusto, sbyte Estres, sbyte Miedo, sbyte Mimo)[] FilasRancho =
    [
        (Potato, 1, 0, 2, 1),
        (CupJelly, 1, -8, 0, 4), (CupJelly, 0, -5, 0, 2),
        (Tablets, 1, -14, 0, 2), (Tablets, 0, -11, 1, -1), (Tablets, 2, -9, 1, -2)
    ];

    private static readonly Comida[] ComidasNuevas =
    [
        new(62, "Squash", "Squash", ["Hearty squash. Builds", "form, eases fatigue."], 500, 0x0E,
            PorGusto: [(0, -2, -2), (-2, -2, 0), (3, 3, -3)], Forma: 5, Cansancio: -10),
        new(40, "Chicken", "Chicken", ["Roast chicken. Eases", "antifatigue habit."], 250, 0x02,
            PorGusto: [(-2, 1, 2), (-4, 0, 4), (1, -1, -1)], Forma: 2, Especial: Especial.Pollo),
        new(66, "Green Tea", "Green Tea", ["Calming tea. Monthly", "use cleanses toxins."], 800, 0x87,
            PorGusto: [(-10, -2, 0), (-12, -2, 2), (-7, -1, -3)], Forma: -2, Especial: Especial.Te)
    ];

    // Objetos del juego que cambian de nombre (pedido de Tomas, 9/12): el Grease tiene forma de lámpara de Aladino.
    private static readonly Renombre[] Renombres =
    [
        new(78, "Jasmine Tea", "Jasmine Tea", ["Fragrant jasmine tea that", "calms and slims down."]),
        // El Silk Hat pasa a ser una roca del desierto de Mandy (modelo del Meteorite, ver ModelosNuevos).
        new(121, "Mandy Rock", "Mandy Rock", ["A stone from the Mandy", "desert. For errantry."])
    ];

    // Objetos del juego que cambian de modelo: (objeto, objeto cuyo modelo usa). La textura sale de su receta en
    // Texturas. Silk Hat (#121) con el Meteorite (#115) como roca del desierto (pedido de Tomas, 9/12).
    private static readonly (uint Id, int Modelo, string Nombre)[] ModelosNuevos =
    [
        (121, 0x73, "Mandy Rock")
    ];

    /// <summary>Todos los modelos que arma el mod: los de las comidas nuevas y los cambiados.</summary>
    private static IEnumerable<(uint Id, int Modelo, string Nombre)> ModelosArmados() =>
        ComidasNuevas.Select(c => (c.Id, c.Modelo, c.Nombre)).Concat(ModelosNuevos);

    // Gusto natural de cada raza principal (en el orden del juego) por las comidas nuevas, en el orden de
    // ComidasNuevas (Squash, Chicken, Green Tea): L le gusta, D no le gusta, - normal.
    private static readonly (string Raza, string Gustos)[] GustosRaza =
    [
        ("Pixie", "-DL"), ("Dragon", "-LD"), ("Centaur", "L--"), ("ColorPandora", "--L"), ("Beaclon", "LD-"),
        ("Henger", "--D"), ("Wracky", "LD-"), ("Golem", "L-D"), ("Zuum", "-L-"), ("Durahan", "DL-"),
        ("Arrowhead", "L-D"), ("Tiger", "DL-"), ("Hopper", "LD-"), ("Hare", "LD-"), ("Baku", "L--"),
        ("Gali", "-DL"), ("Kato", "-LD"), ("Zilla", "-L-"), ("Bajarl", "--L"), ("Mew", "DL-"),
        ("Phoenix", "-DL"), ("Ghost", "L-D"), ("Metalner", "--L"), ("Suezo", "L--"), ("Jill", "-LD"),
        ("Mocchi", "-DL"), ("Joker", "L-D"), ("Gaboo", "-L-"), ("Jell", "D-L"), ("Undine", "-DL"),
        ("Niton", "L--"), ("Mock", "-DL"), ("Ducken", "LD-"), ("Plant", "-DL"), ("Monol", "---"),
        ("Ape", "L-D"), ("Worm", "L--"), ("Naga", "DL-")
    ];

    private static readonly uint[] ComidasJuego = [0, 3, 1, 4, 2, 5, Vacio];
    private static uint* _menuComida;

    private readonly System.Diagnostics.Stopwatch _comidaReloj = new(); // para registrar los cambios al comer
    private IRedirectorController? _redirector;
    private readonly Dictionary<string, string> _redirecciones = new(StringComparer.OrdinalIgnoreCase);
    private string _exeDir = "";

    private static Comida? ComidaDe(uint id) => ComidasNuevas.FirstOrDefault(c => c.Id == id);

    private void InstalarComidaNueva(IReloadedHooks? reloaded)
    {
        if (reloaded == null) return;
        byte[] esperado = [0x6A, 0x00, 0x50, 0x8D, 0x4A, 0xCF];
        var controles = new (string Que, uint Va, byte[] Bytes)[]
        {
            ("lista al abrir", MenuAbrirVa, esperado),
            ("lista al volver", MenuVolverVa, esperado),
            ("precio", PrecioMenuVa, [0x73, 0x0A]),
            ("confirmar", ConfirmarVa, [0x8B, 0x4E, 0x7C, 0x8B, 0xD0])
        };
        var fallan = controles.Where(c => !Coincide(c.Va, c.Bytes)).ToList();
        if (fallan.Count > 0)
        {
            Log("Comidas nuevas desactivadas: el código del menú no es el esperado (" +
                string.Join("; ", fallan.Select(f => $"{f.Que} en 0x{f.Va:X}: " +
                    string.Join(" ", Enumerable.Range(0, f.Bytes.Length).Select(i => ((byte*)(_base + (nint)(f.Va - StaticBase)))[i].ToString("X2"))))) +
                ").", Color.Orange);
            return;
        }

        _menuComida = (uint*)NativeMemory.AllocZeroed(32 * sizeof(uint));

        // Lista del menú.
        var elegir = (nint)(delegate* unmanaged[Stdcall]<uint*, uint*>)&ListaMenuComida;
        string[] asmLista =
        [
            "use32",
            "push ecx",
            "push edx",
            "push eax", // la lista del juego
            $"mov eax, 0x{elegir:X}",
            "call eax", // stdcall: devuelve la lista a usar
            "pop edx",
            "pop ecx"
        ];
        Enganchar(reloaded, asmLista, MenuAbrirVa, AsmHookBehaviour.ExecuteFirst);
        Enganchar(reloaded, asmLista, MenuVolverVa, AsmHookBehaviour.ExecuteFirst);

        // Precio en el menú: "jae" (6 o más → Potato) pasa a "je" (solo el 6, que es "nada elegido todavía").
        var p = (byte*)(_base + (nint)(PrecioMenuVa - StaticBase));
        if (VirtualProtect((nint)p, 1, 0x40, out var antes))
        {
            *p = 0x74;
            VirtualProtect((nint)p, 1, antes, out _);
        }

        // Al confirmar (ecx = comida, edx = gusto): para una comida nueva, la comida base con su gusto.
        var alConfirmar = (nint)(delegate* unmanaged[Stdcall]<uint, int, byte*, int>)&AlConfirmarComida;
        string[] asmConfirmar =
        [
            "use32",
            "push ecx",
            "push edx",
            "push esi", // el menú (su +0x44 lleva a la ficha del monstruo)
            "push edx", // gusto que calculó el juego
            "push ecx", // comida elegida
            $"mov eax, 0x{alConfirmar:X}",
            "call eax", // -1: no tocar; si no, (comida base << 8) | gusto
            "pop edx",
            "pop ecx",
            "cmp eax, -1",
            "je comida_igual",
            "movzx edx, al",
            "shr eax, 8",
            "mov ecx, eax",
            "mov eax, edx", // el gusto también queda en eax (el juego lo guarda en [esi+88h])
            "jmp comida_fin",
            "comida_igual:",
            "mov eax, edx",
            "comida_fin:"
        ];
        Enganchar(reloaded, asmConfirmar, ConfirmarVa, AsmHookBehaviour.ExecuteAfter);

        PrepararArchivosComida();
    }

    private void Enganchar(IReloadedHooks reloaded, string[] asm, uint va, AsmHookBehaviour cuando) =>
        _ganchos.Add(reloaded.CreateAsmHook(asm, _base + (nint)(va - StaticBase), cuando).Activate());

    /// <summary>Archivos de mensajes con los textos de las comidas y sus modelos, servidos por el redirector.</summary>
    private void PrepararArchivosComida()
    {
        _modLoader.GetController<IRedirectorController>()?.TryGetTarget(out _redirector);
        if (_redirector == null)
        {
            Log("Sin el redirector de Reloaded: las comidas nuevas no tienen nombre ni modelo propios.", Color.Orange);
            return;
        }

        try
        {
            _exeDir = Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule!.FileName)!;
            _redirector.Loading += AlCargarArchivo;
        }
        catch (Exception e)
        {
            Log($"No se pudieron preparar los archivos de las comidas nuevas: {e.Message}", Color.Orange);
            return;
        }

        // Los archivos de origen son los datos del juego que extrae "MRDX Extract Data Bin". La primera vez en una PC
        // todavía no están cuando carga este mod (la extracción empieza después): se espera a que aparezcan.
        if (OrigenesComida().All(File.Exists))
        {
            ArmarArchivosComida();
            return;
        }

        Log("Comidas nuevas: esperando a que se extraigan los datos del juego (primera vez en esta PC).");
        Task.Run(EsperarDatosComida);
    }

    private string CarpetaDatos(params string[] partes) =>
        Path.Combine([_exeDir, "Resources", "data", "mf2", "data", .. partes]);

    /// <summary>Archivos del juego de los que salen los textos y los modelos de las comidas nuevas.</summary>
    private IEnumerable<string> OrigenesComida() =>
        new[] { CarpetaDatos("obj", "item_msg_en.obj"), CarpetaDatos("obj", "msg_farm_en.obj") }
            .Concat(ModelosArmados().Select(c => CarpetaDatos("item", "itm", $"item_{c.Modelo:x2}.itm")));

    /// <summary>Espera (hasta 30 minutos) a que estén los archivos de origen, completos (sin cambiar de tamaño).</summary>
    private void EsperarDatosComida()
    {
        try
        {
            var origenes = OrigenesComida().ToList();
            long[]? antes = null;
            for (var reloj = System.Diagnostics.Stopwatch.StartNew(); reloj.Elapsed < TimeSpan.FromMinutes(30); Thread.Sleep(500))
            {
                if (!origenes.All(File.Exists)) { antes = null; continue; }
                var tamanos = origenes.Select(f => new FileInfo(f).Length).ToArray();
                if (antes != null && tamanos.SequenceEqual(antes))
                {
                    Log($"Comidas nuevas: datos del juego listos ({reloj.Elapsed.TotalSeconds:0} s).");
                    ArmarArchivosComida();
                    return;
                }

                antes = tamanos;
            }

            Log("Comidas nuevas: no aparecieron los datos del juego; se arman la próxima vez que abras el juego.", Color.Orange);
        }
        catch (Exception e)
        {
            Log($"Comidas nuevas: error esperando los datos del juego: {e.Message}", Color.Orange);
        }
    }

    private void ArmarArchivosComida()
    {
        try
        {
            var dir = Path.Combine(_modLoader.GetModConfigDirectory(_modConfig.ModId), "comida");
            Directory.CreateDirectory(dir);

            var obj = CarpetaDatos("obj");
            foreach (var (archivo, desde) in new[] { ("item_msg_en.obj", 0), ("msg_farm_en.obj", 336) })
                try
                {
                    var copia = Path.Combine(dir, archivo);
                    File.WriteAllBytes(copia, MensajesConComidas(File.ReadAllBytes(Path.Combine(obj, archivo)), desde));
                    Redirigir(Path.Combine("data", "obj", archivo), copia);
                }
                catch (Exception e)
                {
                    Log($"Comidas nuevas: no se pudo preparar {archivo}: {e.Message}", Color.Orange);
                }

            // Nombres de los objetos de los torneos (premio, descartar un objeto): taikai_en.flk, sección 5. Lo sirve el
            // mod de ligas (Rivales Kokemon), que ya arma ese archivo: acá solo se deja la sección con los renombres.
            try
            {
                var flk = CarpetaDatos("taikai", "taikai_en.flk");
                if (File.Exists(flk))
                {
                    File.WriteAllBytes(Path.Combine(dir, "taikai_nombres.bin"), NombresTorneoRenombrados(File.ReadAllBytes(flk)));
                    Log($"Nombres de torneo: {string.Join(", ", Renombres.Select(r => r.Nombre))} (los sirve el mod de ligas).");
                }
            }
            catch (Exception e)
            {
                Log($"No se pudieron preparar los nombres de los torneos: {e.Message}", Color.Orange);
            }

            var itm = CarpetaDatos("item", "itm");
            // Modelo de cada comida: el del objeto de origen con la textura de su receta (Texturas), armado sobre el
            // archivo del jugador. Un archivo en la carpeta Modelos del mod con el número de la comida (item_42.itm
            // para la #66) le gana, para probar otros. Solo lo usa esa comida; el objeto original no cambia.
            var propios = Path.Combine(_modLoader.GetDirectoryForModId(_modConfig.ModId), "Modelos");
            foreach (var c in ModelosArmados())
                try
                {
                    var modelo = Path.Combine(dir, $"item_{c.Id:x2}.itm");
                    var propio = Path.Combine(propios, $"item_{c.Id:x2}.itm");
                    var origen = File.ReadAllBytes(Path.Combine(itm, $"item_{c.Modelo:x2}.itm"));
                    var armado = Texturas.TieneReceta(c.Id) ? Texturas.Aplicar(c.Id, origen) : origen;
                    if (ModelosNuevos.Any(n => n.Id == c.Id))
                        Log($"{c.Nombre} (#{c.Id}): modelo del objeto #{c.Modelo} ({Texturas.CantidadTexturas(origen)} texturas, receta {(Texturas.TieneReceta(c.Id) ? "aplicada" : "ninguna")}).");
                    if (File.Exists(propio))
                    {
                        var archivo = File.ReadAllBytes(propio);
                        Log($"Comida {c.Nombre}: modelo propio {Path.GetFileName(propio)} " +
                            $"({(archivo.AsSpan().SequenceEqual(armado) ? "igual" : "distinto")} al que arma la receta).", Color.LightGreen);
                        armado = archivo;
                    }

                    File.WriteAllBytes(modelo, armado);
                    Redirigir(Path.Combine("data", "item", "itm", $"item_{c.Id:x2}.itm"), modelo);
                }
                catch (Exception e)
                {
                    Log($"Comida {c.Nombre}: no se pudo armar el modelo: {e.Message}", Color.Orange);
                }

            Log($"Comidas nuevas listas: {string.Join(", ", ComidasNuevas.Select(c => $"{c.Nombre} (#{c.Id})"))}.");
        }
        catch (Exception e)
        {
            Log($"No se pudieron preparar los archivos de las comidas nuevas: {e.Message}", Color.Orange);
        }
    }

    // El juego prueba Resources\mf2\... y Resources\data\mf2\...: se redirigen las dos.
    private void Redirigir(string relativo, string destino)
    {
        foreach (var raiz in new[] { Path.Combine(_exeDir, "Resources", "data", "mf2"), Path.Combine(_exeDir, "Resources", "mf2") })
            RedirigirRuta(Path.GetFullPath(Path.Combine(raiz, relativo)), destino);
    }

    // Se puede llamar desde el hilo que espera los datos del juego mientras el juego abre archivos: con lock.
    private void RedirigirRuta(string origen, string destino)
    {
        lock (_redirecciones)
        {
            _redirector!.RemoveRedirect(origen);
            _redirecciones[origen] = destino;
            _redirector.AddRedirect(origen, destino);
        }
    }

    // Por si el juego abre el archivo con otra forma de la ruta: se registra para la próxima vez.
    private void AlCargarArchivo(string ruta)
    {
        var nombre = Path.GetFileName(ruta);
        List<KeyValuePair<string, string>> lista;
        lock (_redirecciones)
        {
            if (_redirecciones.ContainsKey(ruta)) return;
            lista = _redirecciones.ToList();
        }

        foreach (var (origen, destino) in lista)
        {
            if (!string.Equals(Path.GetFileName(origen), nombre, StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(ruta, destino, StringComparison.OrdinalIgnoreCase)) return;
            RedirigirRuta(ruta, destino);
            return;
        }
    }

    /// <summary>
    ///     Archivo de mensajes con el nombre y la descripción de cada comida nueva, agregados al final y apuntados desde
    ///     los textos vacíos de su objeto. Los textos del juego pueden compartir bytes (los desplazamientos no van
    ///     siempre en orden), así que no se reacomoda nada.
    ///     <paramref name="desde" /> = texto donde empieza la lista de objetos (nombre, descripción, ...).
    /// </summary>
    private static byte[] MensajesConComidas(byte[] b, int desde)
    {
        var textosN = BitConverter.ToInt32(b, 0) / 4;
        var potato = desde < textosN ? BitConverter.ToInt32(b, desde * 4) : -1;
        byte[] esperado = [0xB5, 0x0F, 0xB5, 0x28, 0xB5, 0x2D]; // "Pot"
        if (potato < 0 || potato + esperado.Length > b.Length || !b.AsSpan(potato, esperado.Length).SequenceEqual(esperado))
            throw new InvalidDataException("archivo de mensajes no esperado");

        var salida = new List<byte>(b);
        var punteros = new List<(int Texto, int Desplazamiento)>();
        // Comidas nuevas: sobre objetos sin nombre. Renombres: objetos del juego, se apunta a los textos nuevos.
        var textos = ComidasNuevas.Select(c => (c.Id, c.Nombre, c.Titulo, c.Texto, Vacio: true))
            .Concat(Renombres.Select(r => (r.Id, r.Nombre, r.Titulo, r.Texto, Vacio: false)));
        foreach (var (id, nombre, titulo, texto, vacio) in textos)
        {
            var iNombre = desde + (int)id * 2;
            if (iNombre + 1 >= textosN) throw new InvalidDataException($"no hay lugar para el objeto #{id}");
            if (vacio && b[BitConverter.ToInt32(b, iNombre * 4)] != 0xFF)
                throw new InvalidDataException($"el objeto #{id} ya tiene nombre");

            punteros.Add((iNombre, salida.Count));
            salida.AddRange(Codificar(nombre));
            salida.Add(0xFF);
            punteros.Add((iNombre + 1, salida.Count));
            salida.AddRange([0xD0, 0x80, 0x50, 0x00]);
            salida.AddRange(Codificar(titulo));
            salida.AddRange([0xFD, 0xD0, 0x80, 0x80, 0x80]);
            for (var i = 0; i < texto.Length; i++)
            {
                if (i > 0) salida.Add(0xFD);
                salida.AddRange(Codificar(texto[i]));
            }

            salida.Add(0xFF);
        }

        // El juego lee los desplazamientos como u16.
        if (salida.Count > 0xFFFF) throw new InvalidDataException("los textos nuevos no entran en el archivo");
        var res = salida.ToArray();
        foreach (var (texto, desp) in punteros) BitConverter.GetBytes(desp).CopyTo(res, texto * 4);
        return res;
    }

    // Codificación del juego: 2 bytes por carácter (A=B500, a=B51A, 0=B557, espacio=B561, punto=B534, coma=B539).
    /// <summary>
    ///     Sección 5 de taikai_en.flk (nombres de objetos: tabla de u32 relativos a la sección y textos terminados en
    ///     0xFF) rearmada con los nombres de <see cref="Renombres" />. Se rearma entera para que no crezca si el archivo
    ///     leído ya es el que sirve el mod de ligas.
    /// </summary>
    private static byte[] NombresTorneoRenombrados(byte[] flk)
    {
        var sec = BitConverter.ToInt32(flk, 8 + 5 * 4);
        var fin = flk.Length;
        var cant = BitConverter.ToInt32(flk, sec) / 4;
        var textos = new List<byte[]>();
        for (var i = 0; i < cant; i++)
        {
            var at = sec + BitConverter.ToInt32(flk, sec + i * 4);
            var end = at;
            while (end < fin && flk[end] != 0xFF) end += 2;
            textos.Add(flk[at..Math.Min(end + 1, fin)]);
        }

        foreach (var r in Renombres)
            if (r.Id < cant)
                textos[(int)r.Id] = Codificar(r.Nombre).Append((byte)0xFF).ToArray();

        var salida = new List<byte>(new byte[cant * 4]);
        for (var i = 0; i < cant; i++)
        {
            var pos = BitConverter.GetBytes(salida.Count);
            for (var k = 0; k < 4; k++) salida[i * 4 + k] = pos[k];
            salida.AddRange(textos[i]);
        }

        while (salida.Count % 4 != 0) salida.Add(0);
        return salida.ToArray();
    }

    private static IEnumerable<byte> Codificar(string texto)
    {
        foreach (var c in texto)
        {
            ushort code = c switch
            {
                >= 'A' and <= 'Z' => (ushort)(0xB500 + (c - 'A')),
                >= 'a' and <= 'z' => (ushort)(0xB51A + (c - 'a')),
                >= '0' and <= '9' => (ushort)(0xB557 + (c - '0')),
                ' ' => 0xB561,
                '.' => 0xB534,
                ',' => 0xB539,
                '?' => 0xB537,
                _ => throw new ArgumentException($"Carácter no soportado: {c}")
            };
            yield return (byte)(code >> 8);
            yield return (byte)(code & 0xFF);
        }
    }

    private static byte* TablaObjetos => *(byte**)(_base + (nint)(TablaObjetosVa - StaticBase));

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint* ListaMenuComida(uint* original)
    {
        try
        {
            if (_yo == null) return original;
            for (var i = 0; i < ComidasJuego.Length; i++)
                if (original[i] != ComidasJuego[i]) return original; // otra lista: no se toca

            // Cada vez: si el juego vuelve a cargar la tabla, se pierden los cambios (repetirlos da lo mismo).
            if (!PrepararTabla()) return original;

            var n = 0;
            for (; n < ComidasJuego.Length - 1; n++) _menuComida[n] = original[n];
            foreach (var c in ComidasNuevas) _menuComida[n++] = c.Id;
            _menuComida[n] = Vacio;
            if (_yo._config.VerboseLog) _yo.Log($"Menú de comida: {ComidasNuevas.Length} comidas nuevas al final.");
            return _menuComida;
        }
        catch (Exception e)
        {
            _yo?.Log($"Error armando el menú de comida: {e.Message}", Color.Red);
            return original;
        }
    }

    /// <summary>
    ///     En la tabla de objetos en memoria: cada comida nueva pasa a ser comida, con su precio y sin efectos propios
    ///     (sus registros de efectos quedan con valor 0, o apuntan a uno ya vaciado si el suyo es compartido).
    ///     Antes, las filas de las comidas del juego que cambia el Rancho (<see cref="FilasRancho" />).
    /// </summary>
    private static bool PrepararTabla()
    {
        var tabla = TablaObjetos;
        if (tabla == null) return false;
        foreach (var (comida, gusto, estres, miedo, mimo) in FilasRancho)
        {
            var fila = (sbyte*)(tabla + DeTablaAComidas + (comida * 3 + (gusto == 1 ? 0 : gusto == 0 ? 1 : 2)) * 3);
            fila[0] = estres;
            fila[1] = miedo;
            fila[2] = mimo;
        }

        var efectos = tabla + DeTablaAEfectos;
        uint Registro(uint id) => *(uint*)(efectos + tabla[id * 8 + 6] * 4);

        // Varios objetos pueden compartir un registro (el del #66 es el de #64 a #68): solo se vacían los que no usa
        // ningún otro objeto del juego; las demás comidas nuevas pasan a usar uno de esos. Se repite cada vez que se
        // abre el menú, así que un registro que ya comparten solo comidas nuevas sigue contando como propio.
        byte? vacio = null;
        var compartidas = new List<Comida>();
        foreach (var c in ComidasNuevas)
        {
            var reg = Registro(c.Id);
            var otros = Enumerable.Range(0, Vacio).Count(i => ComidaDe((uint)i) == null && Registro((uint)i) == reg);
            if (otros > 0)
            {
                compartidas.Add(c);
                continue;
            }

            // Registros [tipo u16, índice u16, parámetro u16, valor u16] hasta FFFF: valor 0.
            var r = efectos + reg;
            for (var k = 0; k < 8 * 8 && *(ushort*)(r + k) != 0xFFFF; k += 8) *(short*)(r + k + 6) = 0;
            vacio ??= tabla[c.Id * 8 + 6];
        }

        if (compartidas.Count > 0 && vacio == null)
        {
            _yo?.Log("Comidas nuevas: no hay un registro de efectos propio para vaciar.", Color.Orange);
            return false;
        }

        foreach (var c in compartidas) tabla[c.Id * 8 + 6] = vacio!.Value;

        foreach (var c in ComidasNuevas)
        {
            var ficha = tabla + c.Id * 8;
            *(ushort*)(ficha + 2) = (ushort)c.Precio;
            ficha[7] = TipoComida;
        }

        return true;
    }

    /// <summary>Al confirmar la comida del mes. Devuelve -1 si no es una nueva; si no, (comida base &lt;&lt; 8) | gusto.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int AlConfirmarComida(uint id, int gusto, byte* menu)
    {
        if (_yo is { } yo)
            try
            {
                yo.ComerComidaJuego(id);
            }
            catch (Exception e)
            {
                yo.Log($"Error con la comida del mes #{id}: {e.Message}", Color.Red);
            }

        if (ComidaDe(id) is not { } comida) return -1;
        var elegido = 0;
        try
        {
            elegido = GustoDe(comida, menu, out var porque);
            _yo?.ComerComidaNueva(comida, elegido, porque);
        }
        catch (Exception e)
        {
            _yo?.Log($"Error con la comida nueva: {e.Message}", Color.Red);
        }

        return (int)(ComidaBasePorGusto[elegido] << 8) | elegido;
    }

    /// <summary>Gusto del monstruo por una comida nueva: el suyo propio, o el de su raza por la comida pariente.</summary>
    private static int GustoDe(Comida comida, byte* menu, out string porque)
    {
        porque = "sin datos";
        var ficha = *(byte**)(menu + 0x44);
        var mon = ficha == null ? null : *(byte**)(ficha + 4);
        if (mon == null) return 0;

        int gusta = *(short*)(mon + 0x106), odia = *(short*)(mon + 0x108), raza = *(int*)(mon + 4);
        var ficha2 = $"objeto que le gusta #{gusta}, que no le gusta #{odia}, raza #{raza}";
        if (gusta == comida.Id || gusta == comida.Modelo)
        {
            porque = $"le gusta ese objeto; {ficha2}";
            return 1;
        }

        if (odia == comida.Id || odia == comida.Modelo)
        {
            porque = $"no le gusta ese objeto; {ficha2}";
            return 2;
        }

        var i = Array.IndexOf(ComidasNuevas, comida);
        if (raza < 0 || raza >= GustosRaza.Length || i < 0)
        {
            porque = $"sin dato de raza; {ficha2}";
            return 0;
        }

        porque = $"su raza, {GustosRaza[raza].Raza}; {ficha2}";
        return GustosRaza[raza].Gustos[i] switch { 'L' => 1, 'D' => 2, _ => 0 };
    }

    /// <summary>Fila (estrés, miedo, mimo) que el juego aplica para una comida y un gusto.</summary>
    private static (int Estres, int Miedo, int Mimo) FilaComida(uint comida, int gusto)
    {
        var tabla = TablaObjetos;
        if (tabla == null) return (0, 0, 0);
        var fila = (sbyte*)(tabla + DeTablaAComidas + (comida * 3 + (gusto == 1 ? 0 : gusto == 0 ? 1 : 2)) * 3);
        return (fila[0], fila[1], fila[2]);
    }

    /// <summary>Mes del juego según la semana (el contador va 12 semanas atrás, como en <see cref="EmpiezaMes" />).</summary>
    private static long MesDe(long semana) => (semana + 12) / 4;

    private void ComerComidaNueva(Comida comida, int gusto, string porque)
    {
        if (_game?.Monster is not { } m) return;
        _comidaReloj.Restart();
        Log($"{comida.Nombre}: antes de comer: estrés {m.Stress}, miedo {m.LoyalFear}, mimo {m.LoyalSpoil}, forma {m.FormRaw}, " +
            $"cansancio {m.Fatigue}. Gusto: {NombreGusto[gusto]} ({porque}).");

        // Valores fijos según el gusto. El juego suma después la fila de la comida base: se descuenta acá.
        var fila = FilaComida(ComidaBasePorGusto[gusto], gusto);
        var (estres, miedo, mimo) = comida.PorGusto[gusto];
        m.Stress = (sbyte)Math.Clamp(m.Stress + estres - fila.Estres, 0, 100);
        m.LoyalFear = (byte)Math.Clamp(m.LoyalFear + miedo - fila.Miedo, 0, 100);
        m.LoyalSpoil = (byte)Math.Clamp(m.LoyalSpoil + mimo - fila.Mimo, 0, 100);
        m.FormRaw = (sbyte)Math.Clamp(m.FormRaw + comida.Forma, -100, 100);
        if (comida.Cansancio != 0) m.Fatigue = (byte)Math.Clamp(m.Fatigue + comida.Cansancio, 0, 100);
        Log($"{comida.Nombre}: estrés {estres:+0;-0;0}, miedo {miedo:+0;-0;0}, mimo {mimo:+0;-0;0}, " +
            $"forma {comida.Forma:+0;-0;0}, cansancio {comida.Cansancio:+0;-0;0} (fila base del juego {fila}).");

        switch (comida.Especial)
        {
            case Especial.Te:
                RachaTe(m, comida.Nombre, (r, _) => Math.Min(r + 1, RachaMaxima));
                break;
            case Especial.Pollo:
                BajarToleranciaNuts(m, ToleranciaPollo, comida.Nombre);
                RachaTe(m, comida.Nombre, (r, _) => r <= RachaPollo ? r : null);
                break;
        }
    }

    /// <summary>Comidas del juego con algo extra: Meat (acostumbramiento antifatiga) y Fish (racha del Green Tea).</summary>
    private void ComerComidaJuego(uint id)
    {
        if (_game?.Monster is not { } m) return;
        if (id == Meat) BajarToleranciaNuts(m, ToleranciaMeat, "Meat");
        // Fish: nunca suma; si la racha del té está en 1, la mantiene (ese mes no baja). Tira con la racha que tenga.
        if (id == Fish) RachaTe(m, "Fish", (r, _) => r == RachaPescado ? r : null);
    }

    /// <summary>
    ///     Racha del Green Tea: primero baja 1 por cada mes sin comerlo (ni mantenerla) desde el último; después
    ///     <paramref name="regla" /> da la racha nueva (null: no la toca y sigue bajando como si no hubiera comido).
    ///     Con racha 1 o más, tira siempre con la racha que tenga para bajar 1 de intoxicación.
    /// </summary>
    private void RachaTe(IMonster m, string quien, Func<int, bool, int?> regla)
    {
        var rec = _data.For(m);
        var mes = _week >= 0 ? MesDe(_week) : -1;
        var ultimo = rec.MesesComidas.GetValueOrDefault(ClaveTe, -1);
        var racha = rec.ConstanciaComidas.GetValueOrDefault(ClaveTe);
        if (mes >= 0 && ultimo >= 0 && mes > ultimo + 1) racha = Math.Max(0, racha - (int)(mes - ultimo - 1));

        if (regla(racha, mes >= 0 && ultimo == mes) is { } nueva)
        {
            racha = nueva;
            rec.ConstanciaComidas[ClaveTe] = racha;
            rec.MesesComidas[ClaveTe] = mes;
        }
        else
            Log($"{quien}: relajación {racha}: no la mantiene (sigue bajando), pero tira igual.");
        if (racha < 1)
        {
            Log($"{quien}: relajación 0, sin tirada.");
            return;
        }

        var chance = Math.Min(ChancePorRacha * racha, ChanceMaxima);
        var antes = rec.LifetimeCount;
        if (antes > 0 && _rng.Next(100) < chance) rec.LifetimeCount = antes - 1;
        Log($"{quien}: relajación {racha} (chance {chance} %). " +
            (rec.LifetimeCount < antes ? $"Desintoxica: {antes}→{rec.LifetimeCount}." : $"Esta vez no desintoxicó (intoxicación {antes})."),
            rec.LifetimeCount < antes ? Color.LightGreen : null);
    }

    private void BajarToleranciaNuts(IMonster m, int cuanto, string quien)
    {
        var rec = _data.For(m);
        var clave = KeyFor(Tipo.NutsOil);
        var tol = rec.Tolerance.GetValueOrDefault(clave);
        if (tol > 0) rec.Tolerance[clave] = Math.Max(0, tol - cuanto);
        Log($"{quien}: acostumbramiento antifatiga {tol}→{Math.Max(0, tol - cuanto)}.");
    }

    [DllImport("kernel32")] private static extern bool VirtualProtect(nint address, nint size, uint protect, out uint old);
}
