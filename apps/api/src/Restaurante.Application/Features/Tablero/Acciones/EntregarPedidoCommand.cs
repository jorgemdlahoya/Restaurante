using MediatR;

namespace Restaurante.Application.Features.Tablero.Acciones;

/// <summary>Caja entrega un pedido Lista para entregar ya pagado (017/RF-14, RF-15).</summary>
public sealed record EntregarPedidoCommand(Guid PedidoId) : IRequest<AccionTableroDto>;
