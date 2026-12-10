namespace Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;

/// <summary>
/// Respuesta del registro: el número es el del día en la sucursal; el estado, siempre <c>PendienteConfirmacion</c> aquí.
/// <c>CodigoEnviado</c> dice si el (último) envío del código llegó a hacerse (016/RF-01..RF-03); <c>CodigoPrueba</c> es
/// el código en claro, sólo con el modo de pruebas y nunca en la respuesta repetida (016/RF-02, RF-04).
/// </summary>
public sealed record PedidoRegistradoDto(
    Guid Id, int Numero, string Estado, decimal Total, bool CodigoEnviado, string? CodigoPrueba);
