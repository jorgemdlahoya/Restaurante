using MediatR;

namespace Restaurante.Application.Features.Pedidos.ReenviarCodigoPedido;

/// <summary>Pide otro código para un pedido web del restaurante y la sucursal del contexto (016/RF-09).</summary>
public sealed record ReenviarCodigoPedidoCommand(Guid PedidoId) : IRequest<CodigoReenviadoDto>;
