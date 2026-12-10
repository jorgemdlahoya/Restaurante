namespace Restaurante.Domain.Pedidos;

/// <summary>El pedido no admite la transición de estado solicitada (016/RF-05, RF-12; 017/RF-08).</summary>
public sealed class TransicionInvalidaException(EstadoPedido desde, EstadoPedido hacia)
    : Exception($"El pedido no se puede pasar de {NombresEstado.Visible(desde)} a {NombresEstado.Visible(hacia)}")
{
    public EstadoPedido Desde { get; } = desde;
    public EstadoPedido Hacia { get; } = hacia;
}
