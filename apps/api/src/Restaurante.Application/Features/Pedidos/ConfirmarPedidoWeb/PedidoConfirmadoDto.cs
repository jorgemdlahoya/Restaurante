namespace Restaurante.Application.Features.Pedidos.ConfirmarPedidoWeb;

/// <summary>Respuesta de la confirmación (016/RF-05): número del día y estado (<c>Confirmada</c>).</summary>
public sealed record PedidoConfirmadoDto(int Numero, string Estado);
