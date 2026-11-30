using System.Diagnostics;
using System.Drawing;

namespace MRDX.Custom.ItemTolerance;

/// <summary>
///     Objetos que el monstruo pide (en el entreno) y se le dan: el juego no pasa por la función de dar un objeto, así
///     que se reconocen porque el objeto sale del inventario y, en el mismo momento, el monstruo reacciona (cambia el
///     Fear, el Spoil o el Form). Si es un consumible del Rancho, se aplica su efecto sobre cómo quedó.
/// </summary>
public unsafe partial class Mod
{
    private const int VentanaPedidoMs = 2000;
    private readonly Stopwatch _relojPedidos = Stopwatch.StartNew();
    private Dictionary<uint, int>? _inventarioAnterior;
    private long _msUltimoControlInventario, _msUltimoCambioMonstruo = -100000;
    private readonly List<(uint Id, long Ms)> _salieron = [];

    /// <summary>Lo llama OnMonsterChanged con cada cambio relevante del monstruo.</summary>
    private void AnotarCambioParaPedidos() => _msUltimoCambioMonstruo = _relojPedidos.ElapsedMilliseconds;

    /// <summary>Al cargar: el inventario se vuelve a leer de cero.</summary>
    private void ReiniciarPedidos()
    {
        _inventarioAnterior = null;
        _salieron.Clear();
    }

    private void SeguirPedidos()
    {
        var ahora = _relojPedidos.ElapsedMilliseconds;
        if (ahora - _msUltimoControlInventario < 200) return;
        _msUltimoControlInventario = ahora;
        if (_game?.Monster is not { } m) return;

        var inv = Inventario;
        var cuenta = new Dictionary<uint, int>();
        for (var i = 0; i < Lugares; i++)
            if (inv[i] != Vacio) cuenta[inv[i]] = cuenta.GetValueOrDefault(inv[i]) + 1;

        // La prueba de consumibles y el baúl cambian el inventario por su cuenta; dar un objeto también lo saca.
        var ocupado = _pruebaConsumiblesReloj.IsRunning || _pruebaReloj.IsRunning || _devolverReloj.IsRunning ||
                      _sinceItem.IsRunning && _sinceItem.ElapsedMilliseconds < 5000;
        if (_inventarioAnterior != null && !ocupado)
            foreach (var (id, n) in _inventarioAnterior)
                if (cuenta.GetValueOrDefault(id) == n - 1)
                    _salieron.Add((id, ahora));
        _inventarioAnterior = cuenta;

        foreach (var s in _salieron.ToList())
        {
            if (ahora - s.Ms < VentanaPedidoMs) continue; // espera por si la reacción llega después
            _salieron.Remove(s);
            // Se dio con el menú (la función de dar un objeto llegó cerca): no es un pedido.
            if (_sinceItem.IsRunning && _sinceItem.ElapsedMilliseconds < ahora - s.Ms + VentanaPedidoMs) continue;
            var nombre = Objetos.NombreDe((int)s.Id);
            if (Math.Abs(_msUltimoCambioMonstruo - s.Ms) > VentanaPedidoMs)
            {
                if (_config.VerboseLog) Log($"#{s.Id} {nombre} salió del inventario sin reacción del monstruo (¿venta?).");
                continue;
            }

            if (Consumibles.De((int)s.Id) is not { CambiaEfecto: true } c)
            {
                Log($"Pedido: le diste #{s.Id} {nombre} (sin efecto del Rancho).");
                continue;
            }

            Log($"Pedido: le diste #{s.Id} {c.Nombre}; se aplica su efecto del Rancho sobre cómo quedó.", Color.Yellow);
            try
            {
                AplicarConsumible(new Pending { ItemId = c.Id, Week = _week, ItemName = c.Nombre, Consumible = c, Antes = Estado.De(m) }, c);
            }
            catch (Exception e)
            {
                Log($"Error con el pedido de {c.Nombre}: {e.Message}", Color.Red);
            }
        }
    }
}
