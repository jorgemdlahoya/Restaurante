using MediatR;

namespace Restaurante.Application.Features.Pedidos.ExpirarPedidosPendientes;

/// <summary>
/// Pasa a <c>Expirada</c> los pedidos web de todos los restaurantes que siguen en <c>PendienteConfirmacion</c> más de
/// 15 minutos después de registrarse (016/RF-12). Responde cuántos expiró. Lo envía el proceso en segundo plano.
/// </summary>
public sealed record ExpirarPedidosPendientesCommand : IRequest<int>;
