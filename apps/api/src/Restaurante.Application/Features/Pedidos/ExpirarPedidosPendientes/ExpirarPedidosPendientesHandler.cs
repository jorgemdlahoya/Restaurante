using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Pedidos.ExpirarPedidosPendientes;

/// <summary>
/// Expira de una vez los pedidos web pendientes registrados antes de <c>ahora − Pedido.PlazoConfirmacion</c>
/// (estrictamente: a los 15 minutos exactos todavía no vencen) en todos los restaurantes (016/RF-12). Una
/// confirmación en curso sobre el mismo pedido choca por concurrencia y responde de forma coherente (RF-13).
/// </summary>
public sealed class ExpirarPedidosPendientesHandler(IPedidoRepository pedidos, IReloj reloj)
    : IRequestHandler<ExpirarPedidosPendientesCommand, int>
{
    public Task<int> Handle(ExpirarPedidosPendientesCommand request, CancellationToken cancellationToken) =>
        pedidos.ExpirarPendientesAsync(reloj.Ahora - Pedido.PlazoConfirmacion, cancellationToken);
}
