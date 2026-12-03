using System.Drawing;
using MRDX.Base.Mod.Interfaces;

namespace MRDX.Custom.ItemTolerance;

/// <summary>
///     Qué hizo el monstruo cada semana, para los consumibles con "si…" y "durante…". Se arma con lo que se ve en
///     la semana: la escena de entreno o de errantry, la vuelta de semana del torneo, y cómo cambiaron los stats y el
///     cansancio desde el inicio de la semana (después del objeto). Al cerrar la semana se resuelven los "si… esta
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

        // La escena de entreno no llega (prueba del 30/11): el drill se reconoce porque cambian stats en la semana.
        // Heavy drill: sube dos stats y baja uno; light: sube uno y no baja ninguno (con el Troron del juego puede
        // subir dos, prueba del 3/12). Errantry: la semana salta más de 1. Drill fallido: no cambian stats pero sube
        // el cansancio (no se sabe si era heavy o light).
        Actividad act;
        bool exito;
        if (_vioErrantry || semanas > 1 && !_vioTorneo)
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
            // Sin cambios de stats: Rest baja el cansancio (o lo deja en 0); un drill fallido lo sube; si no, Play.
            act = cansancio < 0 || cansancio == 0 && _inicioSemana.Fatigue == 0 ? Actividad.Rest
                : cansancio > 0 ? Actividad.Fallo : Actividad.Play;
            exito = false;
        }

        FotoDataCierre(act.ToString());
        Log($"Semana cerrada ({semanas}): {act}{(exito ? " (sin fallar)" : "")}. Escenas: entreno {_vioEntreno}, errantry {_vioErrantry}, " +
                $"torneo {_vioTorneo}. Suben: {string.Join(" ", subieron.Select(k => $"{Nombres[k]} {_inicioSemana[k]}→{ahora[k]}"))}; " +
            $"bajan: {string.Join(" ", bajaron.Select(k => $"{Nombres[k]} {_inicioSemana[k]}→{ahora[k]}"))}; cansancio {cansancio:+0;-0;0}.",
            Color.LightBlue);

        var rec = _data.For(m);
        var partes = new List<string>();

        // "si… esta semana": se resuelven con lo que hizo.
        foreach (var d in rec.Diferidos.ToList())
        {
            rec.Diferidos.Remove(d);
            if (Pendiente(d) is not { } x) continue;
            if (x.Ef.Si!.Act != act)
            {
                partes.Add($"{x.C.Nombre}: {Nombres[x.Ef.K]} no (hizo {act}, pedía {x.Ef.Si.Act})");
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
            if (x.Ef.Exito)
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

    /// <summary>"si… la semana pasada": vale si la última semana cerrada es la anterior a esta y fue esa actividad.</summary>
    private bool HizoLaSemanaPasada(MonsterRecord rec, Actividad act) =>
        rec.SemanaCierre == _week && rec.UltimaActividad == act.ToString();
}
