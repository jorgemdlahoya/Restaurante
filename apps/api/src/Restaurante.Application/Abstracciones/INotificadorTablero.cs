namespace Restaurante.Application.Abstracciones;

/// <summary>Tipo de cambio que se avisa a los tableros de Cocina y Caja (017/RF-18).</summary>
public enum TipoCambioTablero
{
    /// <summary>Un pedido acaba de entrar al tablero (confirmado).</summary>
    Nuevo,

    /// <summary>Un pedido que ya estaba en el tablero cambió de estado o de pago.</summary>
    Actualizado,
}

/// <summary>
/// Avisa a los tableros abiertos de una sucursal que un pedido cambió (017/RF-18). El aviso sólo lleva el id del
/// pedido y el tipo de cambio (RNF-03): el tablero recarga su lista por HTTP.
/// </summary>
/// <remarks>
/// Las implementaciones <b>nunca lanzan</b>: si el envío falla registran el fallo (sólo el id del pedido) y vuelven,
/// para que la operación que ya se guardó responda igual (RF-20).
/// </remarks>
public interface INotificadorTablero
{
    Task PedidoCambioAsync(
        Guid restauranteId, Guid sucursalId, Guid pedidoId, TipoCambioTablero tipo, CancellationToken ct);
}
