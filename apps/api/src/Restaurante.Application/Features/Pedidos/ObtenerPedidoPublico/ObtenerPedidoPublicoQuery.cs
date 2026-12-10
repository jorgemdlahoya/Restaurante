using MediatR;

namespace Restaurante.Application.Features.Pedidos.ObtenerPedidoPublico;

/// <summary>Consulta un pedido web del restaurante y la sucursal del contexto (016/RF-14, RF-15).</summary>
public sealed record ObtenerPedidoPublicoQuery(Guid PedidoId) : IRequest<PedidoPublicoDto>;
