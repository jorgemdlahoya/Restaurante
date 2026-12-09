using MediatR;

namespace Restaurante.Application.Features.Pedidos.ConfirmarPedidoWeb;

/// <summary>
/// Confirma con su código un pedido web del restaurante y la sucursal del contexto (016/RF-05). <c>Codigo</c> es
/// anulable para que su forma la valide FluentValidation (016/RF-06).
/// </summary>
public sealed record ConfirmarPedidoWebCommand(Guid PedidoId, string? Codigo) : IRequest<PedidoConfirmadoDto>;
