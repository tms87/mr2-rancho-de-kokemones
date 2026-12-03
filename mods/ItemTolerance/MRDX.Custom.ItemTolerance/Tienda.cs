using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Reloaded.Hooks.Definitions;
using Reloaded.Hooks.Definitions.Enums;

namespace MRDX.Custom.ItemTolerance;

/// <summary>
///     Objetos adicionales en el shop durante la semana de descuentos (la de la carta).
///     El menú de compra (constructor 0x4EC6A0, destructor 0x4EC860) tiene una lista fija de 20 lugares en obj+0x5C
///     (u32, id de objeto). El juego muestra los primeros X+0x2BF0 (byte) y cobra el precio del lugar en X+0x2BF2
///     (u16[20]), con X = 0x7768C0. La semana de descuentos el juego baja esos precios y deja X+0x2C44 en 1.
///     Al abrir el shop esa semana, el mod saca los del juego que pierden su tirada de "prob. de salir" (corre la
///     lista) y pone los objetos sorteados (probabilidad de venta de la tabla) en los lugares
///     siguientes, con su precio de la tabla, y sube la cantidad; al cerrar el shop deja cantidad y precios como
///     estaban. La copia a la ruleta (0x4EAF59) escribe el fin de lista en [cantidad], así que la cantidad llega hasta
///     19. Hallado con la Sonda (sesiones 8-9, 3/12).
/// </summary>
public unsafe partial class Mod
{
    private const uint ShopCtorFinVa = 0x4EC803; // mov dword ptr [esi+0xB0], 8 (esi = menú)
    private const uint ShopDtorVa = 0x4EC886; // mov esi, ecx; mov ecx, [esi+0x54]
    private const uint ShopDatosVa = 0x7768C0;
    private const int ShopMaxLugares = 19;
    private const int AdicionalesDescuento = 5;

    private bool _tiendaLista;
    private uint _shopAbierto;
    private int _shopCantidad = -1;
    private ushort[]? _shopPrecios;

    private static byte* ShopDatos => (byte*)(_base + (nint)(ShopDatosVa - StaticBase));

    private void IntentarTienda(IReloadedHooks reloaded)
    {
        if (_tiendaLista) return;
        byte[] ctor = [0xC7, 0x86, 0xB0, 0x00, 0x00, 0x00, 0x08, 0x00, 0x00, 0x00];
        byte[] dtor = [0x8B, 0xF1, 0x8B, 0x4E, 0x54];
        if (!Coincide(ShopCtorFinVa, ctor) || !Coincide(ShopDtorVa, dtor))
        {
            Log("Shop: el código del juego no es el esperado; sin objetos adicionales en la semana de descuentos.", Color.Orange);
            _tiendaLista = true;
            return;
        }

        var abrir = (nint)(delegate* unmanaged[Stdcall]<uint, void>)&AlAbrirShop;
        var cerrar = (nint)(delegate* unmanaged[Stdcall]<uint, void>)&AlCerrarShop;
        string[] asmAbrir = ["use32", "pushad", "push esi", $"mov eax, 0x{abrir:X}", "call eax", "popad"];
        string[] asmCerrar = ["use32", "pushad", "push ecx", $"mov eax, 0x{cerrar:X}", "call eax", "popad"];
        _ganchos.Add(reloaded.CreateAsmHook(asmAbrir, _base + (nint)(ShopCtorFinVa - StaticBase), AsmHookBehaviour.ExecuteFirst).Activate());
        _ganchos.Add(reloaded.CreateAsmHook(asmCerrar, _base + (nint)(ShopDtorVa - StaticBase), AsmHookBehaviour.ExecuteFirst).Activate());
        _tiendaLista = true;
        Log("Shop: objetos adicionales en la semana de descuentos listos.", Color.LightGreen);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void AlAbrirShop(uint menu)
    {
        try
        {
            _yo?.AbrirShop(menu);
        }
        catch (Exception e)
        {
            _yo?.Log($"Shop: error al agregar objetos: {e.Message}", Color.Red);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void AlCerrarShop(uint menu)
    {
        try
        {
            _yo?.CerrarShop(menu);
        }
        catch (Exception e)
        {
            _yo?.Log($"Shop: error al restaurar: {e.Message}", Color.Red);
        }
    }

    private void AbrirShop(uint menu)
    {
        var x = ShopDatos;
        var descuento = x[0x2C44] == 1;
        var cantidad = (int)x[0x2BF0];
        if (_config.VerboseLog || _config.PruebaConsumibles)
            Log($"Shop abierto: {cantidad} objetos, semana de descuentos {(descuento ? "sí" : "no")} (marca {x[0x2C44]}).");
        if (!descuento || cantidad is < 1 or >= ShopMaxLugares) return;

        var lista = (uint*)(menu + 0x5C);
        var precios = (ushort*)(x + 0x2BF2);
        var yaVende = new HashSet<int>();
        for (var i = 0; i < cantidad; i++) yaVende.Add((int)lista[i]);

        // Misma semana, mismo resultado: la semilla es la semana.
        var rnd = new Random((int)(_week & 0x7FFFFFFF) * 7919 + 17);
        // Cada objeto del juego con "prob. de salir" tira por separado; los que quedan se corren hacia adelante con su
        // precio (el del juego, ya con descuento).
        var quedan = new List<(uint Id, ushort Precio)>();
        var salen = new List<string>();
        for (var i = 0; i < cantidad; i++)
        {
            var sale = Consumibles.De((int)lista[i])?.Sale ?? 0;
            if (sale > 0 && rnd.Next(100) < sale) salen.Add(Objetos.NombreDe((int)lista[i]) ?? $"#{lista[i]}");
            else quedan.Add((lista[i], precios[i]));
        }

        var n = Math.Min(salen.Count + AdicionalesDescuento, ShopMaxLugares - quedan.Count);
        var extra = Consumibles.SortearVenta(n, yaVende, rnd.Next());
        if (extra.Count == 0 && salen.Count == 0)
        {
            Log("Shop: semana de descuentos, pero ningún objeto tiene probabilidad de venta ni de salir en la tabla.", Color.Orange);
            return;
        }

        _shopCantidad = cantidad;
        _shopPrecios = new ushort[20];
        for (var i = 0; i < 20; i++) _shopPrecios[i] = precios[i];
        _shopAbierto = menu;
        var k = 0;
        foreach (var (id, precio) in quedan)
        {
            lista[k] = id;
            precios[k++] = precio;
        }

        foreach (var c in extra)
        {
            lista[k] = (uint)c.Id;
            precios[k++] = (ushort)Math.Clamp(c.Precio, 0, 0x7FFF);
        }

        x[0x2BF0] = (byte)k;
        Log($"Shop: semana de descuentos. Salen: {(salen.Count > 0 ? string.Join(", ", salen) : "ninguno")}. " +
            $"Se agregan: {(extra.Count > 0 ? string.Join(", ", extra.Select(c => $"{c.Nombre} ({c.Precio} G)")) : "ninguno")}. " +
            $"Quedan {k} objetos.", Color.LightGreen);
    }

    private void CerrarShop(uint menu)
    {
        if (menu != _shopAbierto || _shopPrecios == null) return;
        var x = ShopDatos;
        x[0x2BF0] = (byte)_shopCantidad;
        var precios = (ushort*)(x + 0x2BF2);
        for (var i = 0; i < 20; i++) precios[i] = _shopPrecios[i];
        _shopAbierto = 0;
        _shopPrecios = null;
        if (_config.VerboseLog || _config.PruebaConsumibles) Log($"Shop cerrado: cantidad y precios del juego restaurados ({_shopCantidad}).");
    }
}
