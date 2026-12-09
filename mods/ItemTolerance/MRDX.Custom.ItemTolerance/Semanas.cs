using System.Drawing;
using MRDX.Base.Mod.Interfaces;

namespace MRDX.Custom.ItemTolerance;

/// <summary>
///     Qué hizo el monstruo cada semana, para los consumibles con "si…" y "durante…": siempre el historial de
///     actividades del juego (Historial.cs). Lo que se ve en la semana (escenas, torneo, cambios de stats y cansancio)
///     solo decide si el historial no se puede leer; los stats dicen además si el entreno salió bien. Al cerrar la semana se resuelven los "si… esta
///     semana" y se aplica una semana de cada "durante…".
/// </summary>
public partial class Mod
{
    private bool _vioEntreno, _vioErrantry, _vioTorneo;
    private Estado _inicioSemana;
    private bool _hayInicio;
    private readonly System.Diagnostics.Stopwatch _inicioReloj = new();

    private bool LogSemanas => _config.VerboseLog || _config.PruebaConsumibles;

    private void OnEscena(GameScene escena)
    {
        if (escena == GameScene.Training) _vioEntreno = true;
        if (escena == GameScene.Erranty) _vioErrantry = true;
        if (LogSemanas) Log($"  Escena: {escena} (semana {_week}).");
    }

    /// <summary>Fin de torneo (el juego pone la semana anterior y vuelve): esta semana fue Battle.</summary>
    private void VioTorneo()
    {
        _vioTorneo = true;
        if (LogSemanas) Log($"  Torneo visto (semana {_week}).");
    }

    /// <summary>Inicio de semana: cómo está el monstruo ahora (al cargar, al cerrar la semana y después de cada objeto).</summary>
    private void MarcarInicioSemana()
    {
        if (_game?.Monster is not { } m) return;
        _inicioSemana = Estado.De(m);
        _hayInicio = true;
        FotoDataInicio();
    }

    /// <summary>Al cargar la partida, el inicio de semana se toma unos segundos después (cuando el monstruo ya está).</summary>
    private void SeguirInicioSemana()
    {
        if (!_inicioReloj.IsRunning || _inicioReloj.ElapsedMilliseconds < 3000) return;
        _inicioReloj.Reset();
        MarcarInicioSemana();
        _vioEntreno = _vioErrantry = _vioTorneo = false;
    }

    private void CerrarSemana(IMonster m, int semanas)
    {
        var ahora = Estado.De(m);
        var subieron = _hayInicio ? Ef.StatsEntreno.Where(k => ahora[k] > _inicioSemana[k]).ToList() : [];
        var bajaron = _hayInicio ? Ef.StatsEntreno.Where(k => ahora[k] < _inicioSemana[k]).ToList() : [];
        var cansancio = _hayInicio ? ahora.Fatigue - _inicioSemana.Fatigue : 0;

        Actividad act;
        bool exito;
        // Lo que anotó el juego en el historial de semanas del monstruo (fiable), una por semana: si el juego saltó
        // varias semanas juntas (expedition), cada una con la suya. El éxito del entreno no está en el historial:
        // sale de los stats (algún stat subió).
        var porSemana = ActividadesDelJuego(semanas, out var detalle);
        if (porSemana is { } r)
        {
            act = r[^1];
            exito = act is Actividad.Heavy or Actividad.Light or Actividad.Errantry && subieron.Count > 0;
        }
        // Si no se pudo leer el historial: por cómo cambiaron los stats. Heavy drill: sube dos y baja uno; light:
        // sube uno y no baja ninguno (con el Troron del juego puede subir dos). Drill fallido: sube el cansancio
        // sin cambiar stats (no se sabe si era heavy o light).
        else if (_vioErrantry || semanas > 1 && !_vioTorneo)
        {
            act = Actividad.Errantry;
            exito = subieron.Count > 0;
        }
        else if (_vioTorneo)
        {
            act = Actividad.Battle;
            exito = false;
        }
        else if (subieron.Count > 0 || _vioEntreno)
        {
            act = bajaron.Count > 0 ? Actividad.Heavy : Actividad.Light;
            exito = subieron.Count > 0;
        }
        else if (!_hayInicio)
        {
            act = Actividad.Ninguna;
            exito = false;
        }
        else
        {
            act = cansancio < 0 || cansancio == 0 && _inicioSemana.Fatigue == 0 ? Actividad.Rest
                : cansancio > 0 ? Actividad.Fallo : Actividad.Play;
            exito = false;
        }

        FotoDataCierre(act.ToString());
        Log($"Semana cerrada ({semanas}): {act}{(exito ? " (sin fallar)" : "")}. Historial del juego: {detalle}. Torneo visto {_vioTorneo}. Suben: {string.Join(" ", subieron.Select(k => $"{Nombres[k]} {_inicioSemana[k]}→{ahora[k]}"))}; " +
            $"bajan: {string.Join(" ", bajaron.Select(k => $"{Nombres[k]} {_inicioSemana[k]}→{ahora[k]}"))}; cansancio {cansancio:+0;-0;0}.",
            Color.LightBlue);

        var rec = _data.For(m);
        var partes = new List<string>();

        // Actividad de cada semana cerrada, de la más vieja a la más nueva (sin historial, la misma para todas).
        var semanasAct = porSemana is { Count: > 0 } ps && ps.Count == semanas ? ps : Enumerable.Repeat(act, semanas).ToList();

        // "si… esta semana": se resuelven con lo que hizo la semana en que se usó el objeto (la primera que se cierra).
        var actUso = semanasAct[0];
        foreach (var d in rec.Diferidos.ToList())
        {
            rec.Diferidos.Remove(d);
            if (Pendiente(d) is not { } x) continue;
            if (x.Ef.Si!.Act != actUso)
            {
                partes.Add($"{x.C.Nombre}: {Nombres[x.Ef.K]} no (hizo {actUso}, pedía {x.Ef.Si.Act})");
                continue;
            }

            partes.Add($"{x.C.Nombre}: {AplicarSuelto(x.C.Nombre, m, rec, x.Ef)}");
        }

        // "durante…": una aplicación por semana; los que dependen del entreno, una por entreno que no falla.
        foreach (var d in rec.Durantes.ToList())
        {
            if (Pendiente(d) is not { } x)
            {
                rec.Durantes.Remove(d);
                continue;
            }

            var veces = Math.Min(semanas, d.Restan);
            // "durante…" + "si… esta semana": solo las semanas en que hizo esa actividad (cuenta igual la semana).
            if (x.Ef.Si is { Pasada: false } si)
            {
                var suyas = semanasAct.Take(veces).ToList();
                veces = suyas.Count(a => a == si.Act);
                if (veces < suyas.Count)
                    partes.Add($"{x.C.Nombre}: {Nombres[x.Ef.K]} no {(suyas.Count > 1 ? $"en {suyas.Count - veces} de {suyas.Count} semanas" : "esta semana")} (hizo {string.Join("/", suyas)}, pedía {si.Act})");
            }
            else if (x.Ef.Exito)
            {
                var vale = exito && (!x.Ef.Mismo || subieron.Contains(x.Ef.K));
                veces = vale ? 1 : 0;
                if (!vale) partes.Add($"{x.C.Nombre}: {Nombres[x.Ef.K]} no ({act}{(exito ? $", no subió {Nombres[x.Ef.K]}" : ", sin entreno bueno")})");
            }

            for (var i = 0; i < veces; i++) partes.Add($"{x.C.Nombre}: {AplicarSuelto(x.C.Nombre, m, rec, x.Ef)}");
            d.Restan -= semanas;
            if (d.Restan <= 0) rec.Durantes.Remove(d);
        }

        if (partes.Count > 0) Log("Consumibles al cerrar la semana: " + string.Join("; ", partes) + ".", Color.Yellow);

        rec.UltimaActividad = act.ToString();
        rec.SemanaCierre = _week;
        _vioEntreno = _vioErrantry = _vioTorneo = false;
        MarcarInicioSemana();
    }

    private static (Consumible C, Ef Ef)? Pendiente(EfectoPendiente d)
    {
        if (Consumibles.De(d.Item) is not { } c) return null;
        var lista = c.Lista(d.Gusto);
        return d.Indice >= 0 && d.Indice < lista.Length ? (c, lista[d.Indice]) : null;
    }

    /// <summary>
    ///     "si… la semana pasada": el registro más reciente del historial de actividades del juego (la semana
    ///     anterior). Solo si no se puede leer, la última semana que cerró el mod, si es la anterior a esta.
    /// </summary>
    private bool HizoLaSemanaPasada(MonsterRecord rec, Actividad act, out string hizo)
    {
        if (UltimaDelHistorial(out hizo) is { } ultima) return ultima == act;
        hizo = rec.SemanaCierre == _week ? $"{rec.UltimaActividad} según el mod" : "sin dato";
        return rec.SemanaCierre == _week && rec.UltimaActividad == act.ToString();
    }
}
