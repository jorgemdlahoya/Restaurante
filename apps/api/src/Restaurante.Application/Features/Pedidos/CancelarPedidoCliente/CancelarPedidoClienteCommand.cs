using MediatR;
using Restaurante.Application.Features.Pedidos.ObtenerPedidoPublico;

namespace Restaurante.Application.Features.Pedidos.CancelarPedidoCliente;

/// <summary>Cancela el pedido web pendiente del restaurante y la sucursal del contexto (018/RF-15, RF-16).</summary>
public sealed record CancelarPedidoClienteCommand(Guid PedidoId) : IRequest<PedidoPublicoDto>;
