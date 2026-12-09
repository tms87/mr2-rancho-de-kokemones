using System.Diagnostics;
using System.Drawing;
using MRDX.Base.Mod.Interfaces;

namespace MRDX.Custom.ItemTolerance;

/// <summary>
///     Diagnóstico para comprobar efectos de objetos (opción "Preparar prueba de objetos", desactivada por defecto).
///     Solo actúa al cargar una grabación de competencia (ranuras 8 a 14), para no tocar la partida normal:
///     deja al monstruo sano y con vida de sobra, llena el inventario con los objetos a probar y registra cada
///     cambio del monstruo.
/// </summary>
public unsafe partial class Mod
{
    // Torneo (Teromeamn, Kasseitan, Nageel), entrenamiento (Troron, Paradoxine) y desintoxicantes
    // (Gold Peach, Silver Peach, Quack Doll armado con plano).
    private static readonly uint[] ObjetosPrueba = [34, 37, 39, 38, 41, 26, 27, 177];
    private const ushort VidaPrueba = 150;
    private readonly Stopwatch _pruebaReloj = new();

    // Prueba del 9/12: Polish (Rest), Mandy Rock (modelo y nombre nuevos), Perfume x2 (Relajación una vez por mes), Galoe Nut y Perfume Oil (Relajación
    // con intoxicación), Bay Shrimp, Parepare Tea, Ice of Papas, Torles Water y Sun Lamp (errantry), Playmate (play),
    // Match y Toothpick (regular de Nature), Olive Oil (regular de forma), Teromeamn, Nageel y Larox (drogas),
    // Star Prune (battle) y Disc Dish.
    private static readonly uint[] ConsumiblesPrueba = [110, 121, 67, 67, 136, 70, 58, 105, 77, 65, 120, 108, 106, 107, 63, 34, 39, 36, 25, 112];
    private readonly Stopwatch _pruebaConsumiblesReloj = new();

    private long _ultimoControlConsumibles;
    private bool _consumiblesPuestos;

    /// <summary>
    ///     El juego pone el inventario de la grabación un rato después de cargarla (en la prueba de reacciones, el
    ///     inventario escrito a los 3 s se perdía). Desde los 3 s y hasta los 60 s, cada medio segundo: si el inventario
    ///     no es el de la prueba, se vuelve a poner (con los stats). Después ya no se toca.
    /// </summary>
    private void SeguirPruebaConsumibles()
    {
        if (!_pruebaConsumiblesReloj.IsRunning) return;
        var ms = _pruebaConsumiblesReloj.ElapsedMilliseconds;
        if (ms > 60000)
        {
            _pruebaConsumiblesReloj.Reset();
            Log(_consumiblesPuestos
                ? "Prueba de consumibles: lista. Ya se puede guardar la partida para repetirla."
                : "Prueba de consumibles: no se pudo poner el inventario.", _consumiblesPuestos ? Color.LightGreen : Color.Red);
            return;
        }

        if (ms < 3000 || ms - _ultimoControlConsumibles < 500) return;
        _ultimoControlConsumibles = ms;
        var inv = Inventario;
        var esLaPrueba = true;
        for (var i = 0; i < Lugares; i++)
            if (inv[i] != (i < ConsumiblesPrueba.Length ? ConsumiblesPrueba[i] : Vacio)) esLaPrueba = false;
        if (esLaPrueba) return;
        if (_consumiblesPuestos) Log($"Prueba de consumibles: el juego cambió el inventario a los {ms / 1000.0:0.0} s; se vuelve a poner.", Color.Orange);
        PrepararPruebaConsumibles();
        _consumiblesPuestos = true;
    }

    private void PrepararPruebaConsumibles()
    {
        var inv = Inventario;
        for (var i = 0; i < Lugares; i++) inv[i] = i < ConsumiblesPrueba.Length ? ConsumiblesPrueba[i] : Vacio;
        if (_game?.Monster is { } m)
        {
            m.Stress = 84; // el ejemplo del Polish con Rest
            m.LoyalFear = 50;
            m.LoyalSpoil = 50;
            m.Fatigue = 84;
            m.FormRaw = 60; // para ver el regular de la Olive Oil
            if (m.Lifespan < VidaPrueba) m.Lifespan = VidaPrueba;
            var rec = _data.For(m);
            rec.LifetimeCount = 10; // para ver desintoxicar (Relajación, Galoe Nut)
            rec.ConstanciaComidas[ClaveTe] = 0; // Relajación desde 0
            rec.MesesComidas.Remove(ClaveTe);
            Log($"Prueba de consumibles: estrés y cansancio 84, miedo y mimo 50, forma 60, vida {m.Lifespan}, relajación 0, " +
                $"intoxicación {_data.For(m).LifetimeCount}. Power {m.Power}, Intelligence {m.Intelligence}, Skill {m.Skill}, " +
                $"Nature {m.Nature}, Fame {m.Fame}. Raza #{(int)m.GenusMain}, le gusta #{(int)m.ItemLike}, no le gusta #{(int)m.ItemDislike}.", Color.Orange);
        }

        Log($"Prueba de consumibles: inventario: {string.Join(", ", ConsumiblesPrueba.Select(id => $"#{id} {Objetos.NombreDe((int)id)}"))}. " +
            "Esperar el aviso de \"lista\" (1 minuto) antes de dar objetos o guardar.", Color.Orange);
    }

    private bool EsRanuraCompetencia => int.TryParse(_slot, out var s) && s is >= 7 and <= 13;

    private void PrepararPrueba()
    {
        var inv = Inventario;
        for (var i = 0; i < Lugares; i++) inv[i] = i < ObjetosPrueba.Length ? ObjetosPrueba[i] : Vacio;
        if (_game?.Monster is { } m)
        {
            m.Fatigue = 0; // sano, para que no se escape
            m.Stress = 0;
            if (m.Lifespan < VidaPrueba) m.Lifespan = VidaPrueba; // lejos de morirse
            Log($"Prueba de objetos: cansancio 0, estrés 0, vida {m.Lifespan}, intoxicación {_data.For(m).LifetimeCount}.",
                Color.Orange);
        }

        Log($"Prueba de objetos: inventario: {string.Join(", ", ObjetosPrueba.Select(id => $"#{id} {Objetos.NombreDe((int)id)}"))}.",
            Color.Orange);
    }

    // Prueba de comidas: (nombre, racha del Green Tea, meses desde que la tocó por última vez, acostumbramiento
    // antifatiga, intoxicación). Los meses se cuentan hacia atrás desde el mes en que va a comer.
    private static readonly (string Nombre, int Racha, int MesesAtras, int Acostumbramiento, int Intoxicacion)[] EscenariosComida =
    [
        ("base", 0, 0, 0, 5),
        ("racha 4", 4, 1, 0, 10),
        ("racha 2", 2, 1, 0, 10),
        ("racha 1", 1, 1, 0, 10),
        ("racha 4 con 2 meses salteados", 4, 3, 0, 10),
        ("acostumbramiento antifatiga 6", 0, 0, 6, 5)
    ];

    private readonly Stopwatch _pruebaComidaReloj = new();

    private void PrepararPruebaComidas()
    {
        var n = _config.PruebaComidas;
        if (n < 1 || n > EscenariosComida.Length || _game?.Monster is not { } m) return;
        var e = EscenariosComida[n - 1];

        m.Stress = 50;
        m.LoyalFear = 50;
        m.LoyalSpoil = 50;
        m.FormRaw = 0;
        m.Fatigue = 60;
        if (m.Lifespan < VidaPrueba) m.Lifespan = VidaPrueba;

        var rec = _data.For(m);
        rec.LifetimeCount = e.Intoxicacion;
        rec.Tolerance[KeyFor(Tipo.NutsOil)] = e.Acostumbramiento;
        rec.ConstanciaComidas.Remove(ClaveTe);
        rec.MesesComidas.Remove(ClaveTe);

        // Mes en que va a comer: este si estamos en la semana 1, si no el que viene.
        var detalle = "";
        if (e.Racha > 0)
        {
            if (_week < 0)
                detalle = " (¡semana desconocida: no se pudo poner la racha!)";
            else
            {
                var mesComida = MesDe(_week) + ((_week + 12) % 4 == 0 ? 0 : 1);
                rec.ConstanciaComidas[ClaveTe] = e.Racha;
                rec.MesesComidas[ClaveTe] = mesComida - e.MesesAtras;
                detalle = $", último mes con té: {e.MesesAtras} antes del de la comida";
            }
        }

        Log($"Prueba de comidas, escenario {n} ({e.Nombre}): estrés, miedo y mimo 50, forma 0, cansancio 60, " +
            $"intoxicación {e.Intoxicacion}, acostumbramiento antifatiga {e.Acostumbramiento}, racha del Green Tea {e.Racha}{detalle}. " +
            $"Semana {_week} ({((_week + 12) % 4 == 0 ? "es la semana 1 del mes" : "la comida del mes sale al empezar el próximo mes")}).",
            Color.Orange);
    }

    private void RegistrarCambioPrueba(IMonsterChange change)
    {
        var a = change.Previous;
        var b = change.Current;
        var partes = new List<string>();
        void Par(string n, int x, int y)
        {
            if (x != y) partes.Add($"{n} {x}→{y}");
        }

        Par("cansancio", a.Fatigue, b.Fatigue);
        Par("estrés", a.Stress, b.Stress);
        Par("forma", a.FormRaw, b.FormRaw);
        Par("miedo", a.LoyalFear, b.LoyalFear);
        Par("mimo", a.LoyalSpoil, b.LoyalSpoil);
        Par("vida", a.Lifespan, b.Lifespan);
        if (partes.Count > 0) Log($"[prueba] semana {_week}: {string.Join(", ", partes)}", Color.Orange);
    }
}
