using System.Diagnostics;
using System.Drawing;
using MRDX.Base.Mod.Interfaces;

namespace MRDX.Custom.ItemTolerance;

/// <summary>Lo que puede tocar un efecto de consumible (los parámetros del juego más intoxicación y antifatiga).</summary>
public enum Clave
{
    Stress, Fear, Spoil, Form, Fatigue, Lifespan,
    Life, Power, Intelligence, Defense, Skill, Speed,
    Nature, Fame,
    Tox, Antifatiga, Relajacion
}

/// <summary>Lo que hizo el monstruo en una semana (como las condiciones "si…" de la tabla).</summary>
/// <summary>Fallo: un drill que no subió nada (no se sabe si era heavy o light).</summary>
public enum Actividad { Ninguna, Rest, Heavy, Light, Battle, Play, Errantry, Fallo, Expedition, Escapado, Hospital }

/// <summary>Regular: lleva el valor hacia <see cref="Obj" />, <c>V</c> % de la distancia, al menos <see cref="Min" />,
/// sin pasarse. <see cref="Dir" />: 1 solo sube, -1 solo baja, 0 los dos.</summary>
public sealed record Reg(int Obj, int Min, int Dir = 0);

/// <summary>Condición "si…": esta semana (se resuelve al cerrar la semana) o la pasada hizo <see cref="Act" />.</summary>
public sealed record Si(Actividad Act, bool Pasada);

/// <summary>
///     Un efecto: suma <see cref="V" /> (o un valor al azar entre <see cref="V" /> y <see cref="V2" />, ambos
///     incluidos), o ese porcentaje de lo que tiene si <see cref="Pct" />; con <see cref="Ch" /> % de chance.
///     Tox: positivo intoxica (cada punto tira el riesgo de vida), negativo desintoxica. Antifatiga: suma o resta al
///     acostumbramiento antifatiga (el de la Nuts Oil). Relajacion: la racha del Green Tea (sube <c>V</c>, una vez por
///     mes); con <see cref="Mant" />, la mantiene ese mes si está en <c>V</c> o menos. Siempre tira para desintoxicar.
/// </summary>
public sealed record Ef(Clave K, int V, int? V2 = null, bool Pct = false, int Ch = 100, Reg? R = null, Si? Si = null,
    int Dur = 0, bool Exito = false, bool Mismo = false, bool Mant = false)
{
    public static readonly Clave[] StatsEntreno = [Clave.Life, Clave.Power, Clave.Intelligence, Clave.Defense, Clave.Skill, Clave.Speed];
}

/// <summary>
///     Consumible cambiado por el Rancho: precio de compra (la venta es la mitad), efectos y los parámetros del juego
///     cuyo efecto original se reemplaza (<see cref="Pisa" />: el mod deja ese parámetro como estaba antes de darlo
///     más lo que digan sus efectos, así que el efecto original del juego no se suma).
/// </summary>
/// <remarks>
///     <see cref="Like" /> y <see cref="Dislike" /> son la lista completa para ese gusto (el normal con lo del gusto
///     ya sumado). <see cref="RazasL" /> / <see cref="RazasD" />: razas principales (número del juego) a las que les
///     gusta o no. <see cref="QuitaEntreno" />: el efecto de entreno del juego (4 semanas) se reemplaza por los
///     "durante…" de la tabla.
/// </remarks>
public sealed record Consumible(int Id, string Nombre, int Precio, Ef[] Efectos, Clave[] Pisa, Ef[]? Like = null,
    Ef[]? Dislike = null, int[]? RazasL = null, int[]? RazasD = null, bool QuitaEntreno = false, int Venta = 0, int Sale = 0)
{
    public bool CambiaEfecto => Efectos.Length > 0 || Pisa.Length > 0 || Like is { Length: > 0 } || Dislike is { Length: > 0 } || QuitaEntreno;

    /// <summary>Efectos según el gusto (0 normal, 1 le gusta, 2 no le gusta).</summary>
    /// <summary>Si alguna de sus filas (normal, le gusta, no le gusta) toca alguna de esas claves, o las pisa.</summary>
    public bool Define(params Clave[] claves) =>
        Efectos.Concat(Like ?? []).Concat(Dislike ?? []).Any(e => claves.Contains(e.K)) || Pisa.Any(claves.Contains);

    public Ef[] Lista(int gusto) => gusto == 1 && Like is { Length: > 0 } ? Like : gusto == 2 && Dislike is { Length: > 0 } ? Dislike : Efectos;
}

public static partial class Consumibles
{
    // Lista está en otro archivo de la clase parcial: no se puede usar en un inicializador estático de este.
    private static Dictionary<int, Consumible>? _porId;

    public static IEnumerable<Consumible> Todos => Lista;

    /// <summary>
    ///     Sorteo de los objetos adicionales del shop en la semana de descuentos: entre los que tienen probabilidad de
    ///     venta (al menos 1) y no vende ya el juego; mayor probabilidad, más chances. Sin repetir. La semilla es la
    ///     semana, así que en la misma semana sale siempre lo mismo.
    /// </summary>
    public static List<Consumible> SortearVenta(int n, HashSet<int> excluir, int semilla)
    {
        var bolsa = Lista.Where(c => c.Venta > 0 && c.Precio > 0 && !excluir.Contains(c.Id)).ToList();
        var rnd = new Random(semilla);
        var salen = new List<Consumible>();
        while (salen.Count < n && bolsa.Count > 0)
        {
            var tiro = rnd.Next(bolsa.Sum(c => c.Venta));
            var i = 0;
            while (tiro >= bolsa[i].Venta) tiro -= bolsa[i++].Venta;
            salen.Add(bolsa[i]);
            bolsa.RemoveAt(i);
        }

        return salen;
    }

    public static Consumible? De(int id) => (_porId ??= Lista.ToDictionary(c => c.Id)).GetValueOrDefault(id);
}

/// <summary>Los parámetros del monstruo que tocan los consumibles, en un momento dado.</summary>
public readonly record struct Estado(int Stress, int Fear, int Spoil, int Form, int Fatigue, int Lifespan,
    int Life, int Power, int Intelligence, int Defense, int Skill, int Speed, int Nature, int Fame)
{
    public static Estado De(IMonster m) => new(m.Stress, m.LoyalFear, m.LoyalSpoil, m.FormRaw, m.Fatigue, m.Lifespan,
        m.Life, m.Power, m.Intelligence, m.Defense, m.Skill, m.Speed, m.Nature, m.Fame);

    public int this[Clave k] => k switch
    {
        Clave.Stress => Stress, Clave.Fear => Fear, Clave.Spoil => Spoil, Clave.Form => Form, Clave.Fatigue => Fatigue,
        Clave.Lifespan => Lifespan, Clave.Life => Life, Clave.Power => Power, Clave.Intelligence => Intelligence,
        Clave.Defense => Defense, Clave.Skill => Skill, Clave.Speed => Speed, Clave.Nature => Nature, Clave.Fame => Fame, _ => 0
    };
}

public unsafe partial class Mod
{
    // Cambios recientes del monstruo (cómo estaba antes de cada uno): si el juego aplica el efecto del objeto justo
    // antes de avisar que se dio, el estado de antes se toma del primero de los últimos RecentChangeMs.
    private readonly List<(long Ms, Estado Antes)> _cambiosRecientes = [];
    private readonly Stopwatch _relojCambios = Stopwatch.StartNew();
    private int _cuadrosPrecios;

    private static readonly Dictionary<Clave, string> Nombres = new()
    {
        [Clave.Stress] = "estrés", [Clave.Fear] = "miedo", [Clave.Spoil] = "mimo", [Clave.Form] = "forma",
        [Clave.Fatigue] = "cansancio", [Clave.Lifespan] = "vida", [Clave.Life] = "Life", [Clave.Power] = "Power",
        [Clave.Intelligence] = "Intelligence", [Clave.Defense] = "Defense", [Clave.Skill] = "Skill",
        [Clave.Speed] = "Speed", [Clave.Nature] = "Nature", [Clave.Fame] = "Fame", [Clave.Tox] = "intoxicación", [Clave.Antifatiga] = "acostumbramiento antifatiga",
        [Clave.Relajacion] = "relajación"
    };

    private void AnotarCambio(IMonster previo)
    {
        var ahora = _relojCambios.ElapsedMilliseconds;
        _cambiosRecientes.RemoveAll(c => ahora - c.Ms > RecentChangeMs);
        _cambiosRecientes.Add((ahora, Estado.De(previo)));
    }

    /// <summary>Cómo estaba el monstruo antes de darle el objeto.</summary>
    private Estado EstadoAntesDelObjeto(IMonster m)
    {
        var ahora = _relojCambios.ElapsedMilliseconds;
        _cambiosRecientes.RemoveAll(c => ahora - c.Ms > RecentChangeMs);
        var antes = _cambiosRecientes.Count > 0 ? _cambiosRecientes[0].Antes : Estado.De(m);
        _cambiosRecientes.Clear();
        return antes;
    }

    /// <summary>
    ///     Aplica el consumible al cerrar el objeto (ya llegaron los cambios del juego): cada parámetro que pisa queda
    ///     como estaba antes más sus efectos; los que no pisa suman sobre lo que dejó el juego; intoxicación y
    ///     antifatiga se suman aparte. Mismo parámetro varias veces: en orden, y el % y el regular se calculan sobre
    ///     lo que va quedando. Los "durante…" y los "si… esta semana" quedan anotados para el cierre de la semana.
    /// </summary>
    private void AplicarConsumible(Pending p, Consumible c)
    {
        var m = _game!.Monster;
        var rec = _data.For(m);
        var antes = p.Antes;
        var ahora0 = Estado.De(m);
        int Base(Clave k) => c.Pisa.Contains(k) ? antes[k] : ahora0[k];
        var gusto = GustoConsumible(m, c, out var porque);
        var lista = c.Lista(gusto);
        var suma = c.Pisa.ToDictionary(k => k, _ => 0);
        var partes = new List<string> { $"gusto {NombreGusto[gusto]} ({porque})" };
        var toxicos = new List<int>(); // la intoxicación va al final: su riesgo de vida no lo tiene que pisar el de la vida

        for (var i = 0; i < lista.Length; i++)
        {
            var ef = lista[i];
            // "si… la semana pasada" se mira al usarlo, también con "durante…" (si no hizo eso, no arranca).
            if (ef.Si is { Pasada: true } sp && !HizoLaSemanaPasada(rec, sp.Act, out var hizo))
            {
                partes.Add($"{Nombres[ef.K]}: la semana pasada no hizo {sp.Act} ({hizo})");
                continue;
            }

            if (ef.Dur > 0 || ef.Si is { Pasada: false })
            {
                var pend = new EfectoPendiente { Item = c.Id, Gusto = gusto, Indice = i, Restan = ef.Dur, Semana = _week };
                (ef.Dur > 0 ? rec.Durantes : rec.Diferidos).Add(pend);
                partes.Add(ef.Dur > 0
                    ? $"{Nombres[ef.K]}: durante {ef.Dur} semanas{(ef.Si is { Pasada: false } se ? $", las que hace {se.Act}" : "")}"
                    : $"{Nombres[ef.K]}: si esta semana hace {ef.Si!.Act}");
                continue;
            }

            if (ef.Ch < 100 && _rng.Next(100) >= ef.Ch)
            {
                partes.Add($"{Nombres[ef.K]}: no salió ({ef.Ch} %)");
                continue;
            }

            var v = ef.V2 is { } v2 ? Sortear(ef, v2, m, antes) : ef.V;
            switch (ef.K)
            {
                case Clave.Tox when ef.Pct:
                    partes.Add(Toxico(c.Nombre, m, rec, v, true));
                    break;
                case Clave.Tox:
                    toxicos.Add(v);
                    break;
                case Clave.Antifatiga:
                    partes.Add(Antifatiga(rec, v));
                    break;
                case Clave.Relajacion:
                    partes.Add(Relajacion(c.Nombre, m, ef, v));
                    break;
                default:
                {
                    var actual = Base(ef.K) + suma.GetValueOrDefault(ef.K);
                    suma[ef.K] = suma.GetValueOrDefault(ef.K) + Delta(ef, v, actual);
                    break;
                }
            }
        }

        foreach (var (k, d) in suma)
        {
            var objetivo = Limitar(k, Base(k) + d);
            var ahora = Estado.De(m)[k];
            if (ahora != objetivo) Poner(m, k, objetivo);
            partes.Add($"{Nombres[k]} {Base(k)}→{objetivo} (sin mod: {ahora})");
        }

        foreach (var v in toxicos) partes.Add(Toxico(c.Nombre, m, rec, v, false));

        if (c.QuitaEntreno)
        {
            // El efecto de entreno del juego (4 semanas) lo reemplazan los "durante…" de la tabla.
            partes.Add($"efecto de entreno del juego: droga {m.Drug}, {m.DrugDuration} semanas → se quita");
            m.Drug = 0;
            m.DrugDuration = 0;
        }

        Log($"{c.Nombre}: {string.Join(", ", partes)}.", Color.Yellow);
    }

    /// <summary>Cuánto cambia un efecto de stat sobre <paramref name="actual" />: suma, % o regular.</summary>
    private static int Delta(Ef ef, int v, int actual)
    {
        if (ef.R is { } r)
        {
            var dist = r.Obj - actual;
            if (dist == 0 || r.Dir > 0 && dist < 0 || r.Dir < 0 && dist > 0) return 0;
            var paso = Math.Max(r.Min, (int)Math.Round(Math.Abs(dist) * v / 100.0, MidpointRounding.AwayFromZero));
            return Math.Sign(dist) * Math.Min(Math.Abs(dist), paso);
        }

        return ef.Pct ? (int)Math.Round(actual * v / 100.0, MidpointRounding.AwayFromZero) : v;
    }

    /// <summary>
    ///     Relajación (la racha del Green Tea, la misma para todos los consumibles): sube <paramref name="v" /> una vez
    ///     por mes (si ya subió o se mantuvo este mes, la mantiene), hasta 10; negativo la baja; "mantener" la deja igual
    ///     si está en V o menos. Siempre tira para bajar 1 de intoxicación con la racha que quede.
    /// </summary>
    private string Relajacion(string nombre, IMonster m, Ef ef, int v)
    {
        if (ef.Mant) RachaTe(m, nombre, (r, _) => r <= v ? r : null);
        else if (v >= 0) RachaTe(m, nombre, (r, _) => Math.Min(r + v, RachaMaxima));
        else RachaTe(m, nombre, (r, _) => Math.Max(0, r + v));
        return ef.Mant ? $"relajación: mantener si ≤ {v}" : $"relajación {v:+0;-0;0}";
    }

    private string Antifatiga(MonsterRecord rec, int v)
    {
        var clave = KeyFor(Tipo.NutsOil);
        var tol = rec.Tolerance.GetValueOrDefault(clave);
        var nuevo = Math.Max(0, v > 0 ? Math.Min(_config.MaxTolerance + 1, tol + v) : tol + v);
        rec.Tolerance[clave] = nuevo;
        return $"acostumbramiento antifatiga {tol}→{nuevo}";
    }

    /// <summary>Aplica un efecto suelto (de un "durante…" o de un "si… esta semana") sobre cómo está ahora.</summary>
    private string AplicarSuelto(string nombre, IMonster m, MonsterRecord rec, Ef ef)
    {
        if (ef.Ch < 100 && _rng.Next(100) >= ef.Ch) return $"{Nombres[ef.K]}: no salió ({ef.Ch} %)";
        var estado = Estado.De(m);
        var v = ef.V2 is { } v2 ? Sortear(ef, v2, m, estado) : ef.V;
        switch (ef.K)
        {
            case Clave.Tox: return Toxico(nombre, m, rec, v, ef.Pct);
            case Clave.Antifatiga: return Antifatiga(rec, v);
            case Clave.Relajacion: return Relajacion(nombre, m, ef, v);
            default:
            {
                var antes = estado[ef.K];
                var objetivo = Limitar(ef.K, antes + Delta(ef, v, antes));
                if (objetivo != antes) Poner(m, ef.K, objetivo);
                return $"{Nombres[ef.K]} {antes}→{objetivo}";
            }
        }
    }

    /// <summary>
    ///     Gusto del monstruo por un consumible: el objeto que le gusta o no le gusta de su ficha manda; si no, el de
    ///     su raza principal (tabla de consumibles).
    /// </summary>
    private static int GustoConsumible(IMonster m, Consumible c, out string porque)
    {
        int gusta = (int)m.ItemLike, odia = (int)m.ItemDislike, raza = (int)m.GenusMain;
        if (gusta == c.Id) { porque = "es el objeto que le gusta"; return 1; }
        if (odia == c.Id) { porque = "es el objeto que no le gusta"; return 2; }
        if (c.RazasL?.Contains(raza) == true) { porque = $"a su raza (#{raza}) le gusta"; return 1; }
        if (c.RazasD?.Contains(raza) == true) { porque = $"a su raza (#{raza}) no le gusta"; return 2; }
        porque = $"raza #{raza}, le gusta #{gusta}, no le gusta #{odia}";
        return 0;
    }

    /// <summary>Valor al azar del rango. Restar vida usa el mismo sesgo que los demás objetos (más grande de viejo).</summary>
    private int Sortear(Ef ef, int v2, IMonster m, Estado antes)
    {
        int lo = Math.Min(ef.V, v2), hi = Math.Max(ef.V, v2);
        if (ef.K == Clave.Lifespan && hi <= 0)
        {
            var vivida = m.Age + antes.Lifespan > 0 ? (double)m.Age / (m.Age + antes.Lifespan) : 0.5;
            return -new Efecto("", VidaMin: -hi, VidaMax: -lo).RestaVida(_rng, vivida);
        }

        return _rng.Next(lo, hi + 1);
    }

    private string Toxico(string nombre, IMonster m, MonsterRecord rec, int v, bool pct)
    {
        var antes = rec.LifetimeCount;
        if (pct)
        {
            // Solo desintoxica: el porcentaje de la intoxicación, redondeado para arriba.
            if (v < 0) rec.LifetimeCount = Math.Max(0, antes - (int)Math.Ceiling(Math.Max(antes, 0) * -v / 100.0));
            return $"intoxicación {antes}→{rec.LifetimeCount}";
        }

        if (v < 0)
        {
            rec.LifetimeCount = Math.Max(0, antes + v);
            return $"desintoxica {antes}→{rec.LifetimeCount}";
        }

        for (var i = 0; i < v; i++) Intoxicar(nombre, m, rec);
        return $"intoxica {antes}→{rec.LifetimeCount}";
    }

    private static int Limitar(Clave k, int v) => k switch
    {
        Clave.Form or Clave.Nature => Math.Clamp(v, -100, 100),
        Clave.Fame => Math.Clamp(v, 0, 100),
        Clave.Stress or Clave.Fear or Clave.Spoil or Clave.Fatigue => Math.Clamp(v, 0, 100),
        Clave.Lifespan => Math.Clamp(v, 1, ushort.MaxValue),
        _ => Math.Clamp(v, 0, 999)
    };

    private static void Poner(IMonster m, Clave k, int v)
    {
        switch (k)
        {
            case Clave.Stress: m.Stress = (sbyte)v; break;
            case Clave.Fear: m.LoyalFear = (byte)v; break;
            case Clave.Spoil: m.LoyalSpoil = (byte)v; break;
            case Clave.Form: m.FormRaw = (sbyte)v; break;
            case Clave.Fatigue: m.Fatigue = (byte)v; break;
            case Clave.Lifespan: m.Lifespan = (ushort)v; break;
            case Clave.Life: m.Life = (ushort)v; break;
            case Clave.Power: m.Power = (ushort)v; break;
            case Clave.Intelligence: m.Intelligence = (ushort)v; break;
            case Clave.Defense: m.Defense = (ushort)v; break;
            case Clave.Skill: m.Skill = (ushort)v; break;
            case Clave.Speed: m.Speed = (ushort)v; break;
            case Clave.Nature:
                // Nature se guarda en otra escala (NatureRaw): se corre lo que falta para llegar.
                m.NatureRaw = MonsterHelper.NatureModToRaw((short)(MonsterHelper.NatureRawToMod(m.NatureRaw) + v - m.Nature));
                break;
            case Clave.Fame: m.Fame = (byte)v; break;
        }
    }

    // ------------------------------------------------------------------
    // Precios
    // ------------------------------------------------------------------

    // Para ubicar compra y venta en la ficha de 8 bytes del objeto: dos objetos que el Rancho no cambia de precio.
    private static readonly (uint Id, ushort Compra, ushort Venta)[] Referencias = [(14, 60, 10), (74, 250, 100)];
    private int _desCompra = -1, _desVenta = -1;
    private bool _avisoPrecios;

    /// <summary>
    ///     Cada tanto (la tabla de objetos se puede volver a cargar): compra = precio de la tabla del Rancho, venta = la
    ///     mitad. Los que el juego no vende en tienda (compra -1) siguen sin venderse: solo cambia la venta.
    /// </summary>
    private void AplicarPrecios()
    {
        if (++_cuadrosPrecios < 60) return;
        _cuadrosPrecios = 0;
        var tabla = TablaObjetos;
        if (tabla == null) return;

        if (_desCompra < 0 || _desVenta < 0)
        {
            foreach (var o in new[] { 0, 2, 4 })
            {
                if (Referencias.All(r => *(ushort*)(tabla + r.Id * 8 + o) == r.Compra)) _desCompra = o;
                if (Referencias.All(r => *(ushort*)(tabla + r.Id * 8 + o) == r.Venta)) _desVenta = o;
            }

            if (_desCompra < 0 || _desVenta < 0)
            {
                if (!_avisoPrecios)
                {
                    _avisoPrecios = true;
                    Log("Consumibles: no se encontraron compra y venta en la tabla de objetos; los precios quedan como en el juego. " +
                        $"Mango: {Bytes(tabla + 14 * 8, 8)}, Soil: {Bytes(tabla + 74 * 8, 8)}.", Color.Orange);
                }

                return;
            }

            Log($"Consumibles: compra en +{_desCompra} y venta en +{_desVenta} de la ficha del objeto.");
        }

        foreach (var c in Consumibles.Todos)
        {
            if (c.Precio < 0) continue; // sin precio propio: queda el del juego
            var ficha = tabla + c.Id * 8;
            var compra = (ushort*)(ficha + _desCompra);
            var venta = (ushort*)(ficha + _desVenta);
            // También los que hoy no se venden en tienda (compra -1): quedan con precio por si más adelante se
            // compran (Tomas, 3/12). La tienda sigue sin ofrecerlos: eso no depende de este número.
            if (*compra != c.Precio) *compra = (ushort)c.Precio;
            if (*venta != c.Precio / 2) *venta = (ushort)(c.Precio / 2);
        }
    }
}
