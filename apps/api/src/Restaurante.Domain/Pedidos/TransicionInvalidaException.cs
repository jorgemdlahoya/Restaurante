namespace Restaurante.Domain.Pedidos;

/// <summary>El pedido no admite la transición de estado solicitada (016/RF-05, RF-12).</summary>
public sealed class TransicionInvalidaException(EstadoPedido desde, EstadoPedido hacia)
    : Exception($"No se puede pasar el pedido de {desde} a {hacia}")
{
    public EstadoPedido Desde { get; } = desde;
    public EstadoPedido Hacia { get; } = hacia;
}
