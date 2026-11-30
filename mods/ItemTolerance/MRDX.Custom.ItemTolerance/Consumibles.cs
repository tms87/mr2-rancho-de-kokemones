using System.Diagnostics;
using System.Drawing;
using MRDX.Base.Mod.Interfaces;

namespace MRDX.Custom.ItemTolerance;

/// <summary>Lo que puede tocar un efecto de consumible (los parámetros del juego más intoxicación y antifatiga).</summary>
public enum Clave
{
    Stress, Fear, Spoil, Form, Fatigue, Lifespan,
    Life, Power, Intelligence, Defense, Skill, Speed,
    Tox, Antifatiga
}

/// <summary>
///     Un efecto: suma <see cref="V" /> (o un valor al azar entre <see cref="V" /> y <see cref="V2" />, ambos
///     incluidos), o ese porcentaje de lo que tiene si <see cref="Pct" />; con <see cref="Ch" /> % de chance.
///     Tox: positivo intoxica (cada punto tira el riesgo de vida), negativo desintoxica. Antifatiga: suma o resta al
///     acostumbramiento antifatiga (el de la Nuts Oil).
/// </summary>
public sealed record Ef(Clave K, int V, int? V2 = null, bool Pct = false, int Ch = 100);

/// <summary>
///     Consumible cambiado por el Rancho: precio de compra (la venta es la mitad), efectos y los parámetros del juego
///     cuyo efecto original se reemplaza (<see cref="Pisa" />: el mod deja ese parámetro como estaba antes de darlo
///     más lo que digan sus efectos, así que el efecto original del juego no se suma).
/// </summary>
public sealed record Consumible(int Id, string Nombre, int Precio, Ef[] Efectos, Clave[] Pisa)
{
    public bool CambiaEfecto => Efectos.Length > 0 || Pisa.Length > 0;
}

public static partial class Consumibles
{
    // Lista está en otro archivo de la clase parcial: no se puede usar en un inicializador estático de este.
    private static Dictionary<int, Consumible>? _porId;

    public static IEnumerable<Consumible> Todos => Lista;

    public static Consumible? De(int id) => (_porId ??= Lista.ToDictionary(c => c.Id)).GetValueOrDefault(id);
}

/// <summary>Los parámetros del monstruo que tocan los consumibles, en un momento dado.</summary>
public readonly record struct Estado(int Stress, int Fear, int Spoil, int Form, int Fatigue, int Lifespan,
    int Life, int Power, int Intelligence, int Defense, int Skill, int Speed)
{
    public static Estado De(IMonster m) => new(m.Stress, m.LoyalFear, m.LoyalSpoil, m.FormRaw, m.Fatigue, m.Lifespan,
        m.Life, m.Power, m.Intelligence, m.Defense, m.Skill, m.Speed);

    public int this[Clave k] => k switch
    {
        Clave.Stress => Stress, Clave.Fear => Fear, Clave.Spoil => Spoil, Clave.Form => Form, Clave.Fatigue => Fatigue,
        Clave.Lifespan => Lifespan, Clave.Life => Life, Clave.Power => Power, Clave.Intelligence => Intelligence,
        Clave.Defense => Defense, Clave.Skill => Skill, Clave.Speed => Speed, _ => 0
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
        [Clave.Speed] = "Speed", [Clave.Tox] = "intoxicación", [Clave.Antifatiga] = "acostumbramiento antifatiga"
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
    ///     como estaba antes más sus efectos; intoxicación y antifatiga se suman aparte.
    ///     Mismo parámetro varias veces: en orden, y el % se calcula sobre lo que va quedando.
    /// </summary>
    private void AplicarConsumible(Pending p, Consumible c)
    {
        var m = _game!.Monster;
        var rec = _data.For(m);
        var antes = p.Antes;
        var suma = c.Pisa.ToDictionary(k => k, _ => 0);
        var partes = new List<string>();
        var toxicos = new List<int>(); // la intoxicación va al final: su riesgo de vida no lo tiene que pisar el de la vida

        foreach (var ef in c.Efectos)
        {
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
                {
                    var clave = KeyFor(Tipo.NutsOil);
                    var tol = rec.Tolerance.GetValueOrDefault(clave);
                    var nuevo = Math.Max(0, v > 0 ? Math.Min(_config.MaxTolerance + 1, tol + v) : tol + v);
                    rec.Tolerance[clave] = nuevo;
                    partes.Add($"acostumbramiento antifatiga {tol}→{nuevo}");
                    break;
                }
                default:
                {
                    var actual = antes[ef.K] + suma.GetValueOrDefault(ef.K);
                    var d = ef.Pct ? (int)Math.Round(actual * v / 100.0, MidpointRounding.AwayFromZero) : v;
                    suma[ef.K] = suma.GetValueOrDefault(ef.K) + d;
                    break;
                }
            }
        }

        foreach (var (k, d) in suma)
        {
            var objetivo = Limitar(k, antes[k] + d);
            var ahora = Estado.De(m)[k];
            if (ahora != objetivo) Poner(m, k, objetivo);
            partes.Add($"{Nombres[k]} {antes[k]}→{objetivo} (sin mod: {ahora})");
        }

        foreach (var v in toxicos) partes.Add(Toxico(c.Nombre, m, rec, v, false));

        Log($"{c.Nombre}: {string.Join(", ", partes)}.", Color.Yellow);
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
        Clave.Form => Math.Clamp(v, -100, 100),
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
            var ficha = tabla + c.Id * 8;
            var compra = (ushort*)(ficha + _desCompra);
            var venta = (ushort*)(ficha + _desVenta);
            if (*compra != 0xFFFF && *compra != c.Precio) *compra = (ushort)c.Precio;
            if (*venta != c.Precio / 2) *venta = (ushort)(c.Precio / 2);
        }
    }
}
