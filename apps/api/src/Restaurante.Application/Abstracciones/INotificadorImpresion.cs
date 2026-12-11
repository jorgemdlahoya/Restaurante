namespace Restaurante.Application.Abstracciones;

/// <summary>
/// Avisa a los teléfonos de impresión conectados de una sucursal que hay un pedido nuevo guardado con trabajos de
/// impresión (021/RF-19). El aviso sólo lleva el id del pedido: el teléfono consulta su cola por HTTP.
/// </summary>
/// <remarks>
/// Las implementaciones <b>nunca lanzan</b>: si el envío falla registran el fallo (sólo el id del pedido) y vuelven,
/// para que la confirmación ya guardada responda igual (021/RF-20).
/// </remarks>
public interface INotificadorImpresion
{
    Task NuevoPedidoGuardadoAsync(Guid restauranteId, Guid sucursalId, Guid pedidoId, CancellationToken ct);
}
