using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Reloaded.Hooks.Definitions;
using Reloaded.Hooks.Definitions.Enums;

namespace MRDX.Custom.ItemTolerance;

/// <summary>
///     Objetos que pide el monstruo. No pasan por el inventario ni por el aviso de "objeto dado" (H_ItemUsed): se
///     pagan y se le dan en el momento. Los dos caminos terminan en la función del juego que aplica los efectos del
///     objeto (0x4BE8B0, ecx = objeto; la llama el objeto de "comer" que arma 0x4E9390), que recorre sus registros en
///     la tabla de efectos (0x4BDF90). El mod se engancha ahí: si el objeto no viene de un aviso reciente de
///     H_ItemUsed, es un pedido y se abre la misma ventana que con un objeto dado, para que se aplique el efecto del
///     Rancho. Encontrado en la imagen del exe copiada por la Sonda (sesión 7, 30/11).
/// </summary>
public unsafe partial class Mod
{
    // Dentro de 0x4BE8B0, después de descartar el objeto "nada" (0xB3): "mov eax, [0x76E294]" (sin saltos relativos).
    private const uint AplicarObjetoVa = 0x4BE8BE;

    // Un aviso de H_ItemUsed y la llamada a los efectos del mismo objeto están a 30-80 ms; más que esto, es otro.
    private const int MismoObjetoMs = 1500;

    private int _pedidoId = -1;
    private readonly System.Diagnostics.Stopwatch _pedidoReloj = new();

    private IReloadedHooks? _reloadedPedidos;
    private readonly System.Diagnostics.Stopwatch _pedidosReloj = new();
    private bool _pedidosListos;

    private void InstalarPedidos(IReloadedHooks? reloaded)
    {
        if (reloaded == null) return;
        _reloadedPedidos = reloaded;
        if (!IntentarPedidos(false)) _pedidosReloj.Restart(); // se reintenta unos segundos (ver SeguirPedidos)
    }

    /// <summary>Si al cargar el código todavía no estaba como se espera, se reintenta en cada cuadro hasta 20 s.</summary>
    private void SeguirPedidos()
    {
        if (!_pedidosReloj.IsRunning || _pedidosReloj.ElapsedMilliseconds < 500) return;
        var ultimo = _pedidosReloj.ElapsedMilliseconds > 20000;
        if (IntentarPedidos(ultimo) || ultimo) _pedidosReloj.Reset();
        else _pedidosReloj.Restart();
    }

    private bool IntentarPedidos(bool avisar)
    {
        if (_pedidosListos || _reloadedPedidos is not { } reloaded) return true;
        // mov eax, [tabla de objetos]: la dirección va reubicada (el exe no siempre carga en 0x400000).
        var tabla = BitConverter.GetBytes((uint)(_base + (nint)(TablaObjetosVa - StaticBase)));
        byte[] esperado = [0xA1, tabla[0], tabla[1], tabla[2], tabla[3], 0x53, 0x56, 0x57, 0x0F, 0xB7, 0xF9];
        if (!Coincide(AplicarObjetoVa, esperado))
        {
            var p = (byte*)(_base + (nint)(AplicarObjetoVa - StaticBase - 0xE));
            var hay = string.Join(" ", Enumerable.Range(0, 0xE + esperado.Length).Select(i => p[i].ToString("X2")));
            if (avisar)
                Log($"Objetos pedidos: el código del juego no es el esperado{(avisar ? "; los pedidos usan solo el efecto del juego" : ", se reintenta")}. " +
                    $"En 0x{AplicarObjetoVa - 0xE:X}: {hay}.", Color.Orange);
            return false;
        }

        var cb = (nint)(delegate* unmanaged[Stdcall]<uint, void>)&AlAplicarObjeto;
        string[] asm =
        [
            "use32",
            "push ecx",
            "push edx",
            "push ecx", // objeto (cx)
            $"mov eax, 0x{cb:X}",
            "call eax",
            "pop edx",
            "pop ecx"
        ];
        _ganchos.Add(reloaded.CreateAsmHook(asm, _base + (nint)(AplicarObjetoVa - StaticBase), AsmHookBehaviour.ExecuteFirst).Activate());
        _pedidosListos = true;
        Log("Objetos pedidos: gancho instalado.", Color.LightGreen);
        IntentarTienda(reloaded); // el código del juego ya está listo
        return true;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void AlAplicarObjeto(uint ecx)
    {
        if (_yo is not { } yo) return;
        try
        {
            yo.ObjetoAplicado((int)(ecx & 0xFFFF));
        }
        catch (Exception e)
        {
            yo.Log($"Error con el objeto pedido: {e.Message}", Color.Red);
        }
    }

    /// <summary>El juego va a aplicar los efectos de un objeto (dado o pedido).</summary>
    private void ObjetoAplicado(int itemId)
    {
        // La comida del mes (0-5, 174 y las nuevas) también pasa por acá: no es un pedido.
        if (itemId is <= 5 or 174 or 62 or 40 or 66)
        {
            if (_config.VerboseLog || _config.PruebaConsumibles) Log($"  Efectos del objeto #{itemId} {Objetos.NombreDe(itemId)} (comida del mes).");
            return;
        }

        ReaccionPorGusto(itemId);
        var dado = _sinceItem.IsRunning && _sinceItem.ElapsedMilliseconds < MismoObjetoMs;
        if (_config.VerboseLog || _config.PruebaConsumibles)
            Log($"  Efectos del objeto #{itemId} {Objetos.NombreDe(itemId)} ({(dado ? $"dado hace {_sinceItem.ElapsedMilliseconds} ms" : "pedido")}).");
        if (dado) return;

        if (_game?.Monster is not { } m) return;
        Log($"Objeto pedido: #{itemId} {Objetos.NombreDe(itemId)}. Cansancio {m.Fatigue}, Estrés {m.Stress}, " +
            $"Mimo {m.LoyalSpoil}, Miedo {m.LoyalFear}.", Color.LightGreen);
        _pedidoId = itemId;
        _pedidoReloj.Restart();
        EmpezarObjeto(itemId, true);
    }

    /// <summary>El aviso de H_ItemUsed llegó justo después de un "pedido" del mismo objeto: era un objeto dado.</summary>
    private bool EraPedido(int itemId)
    {
        if (_pedidoId != itemId || !_pedidoReloj.IsRunning || _pedidoReloj.ElapsedMilliseconds > MismoObjetoMs) return false;
        _pedidoReloj.Reset();
        _pedidoId = -1;
        if (_pending is { Pedido: true } p) p.Pedido = false;
        Log($"  El objeto #{itemId} era dado, no pedido (el aviso llegó después de los efectos).");
        return true;
    }
}
