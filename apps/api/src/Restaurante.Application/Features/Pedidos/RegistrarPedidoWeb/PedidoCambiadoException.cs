using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;

/// <summary>El menú cambió desde que el cliente armó su pedido (015/RF-10); se traduce a 409 con <c>cambios</c> y <c>total</c>.</summary>
public sealed class PedidoCambiadoException(IReadOnlyList<CambioPedido> cambios, decimal total)
    : Exception(MensajesPedido.PedidoCambio)
{
    public IReadOnlyList<CambioPedido> Cambios { get; } = cambios;

    /// <summary>Total de las líneas que siguen siendo válidas, con los precios nuevos.</summary>
    public decimal Total { get; } = total;
}
