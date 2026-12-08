namespace Restaurante.Domain.Pedidos;

/// <summary>Ciclo de vida de un pedido; todo pedido web nace en <see cref="PendienteConfirmacion"/> (015/RF-05).</summary>
public enum EstadoPedido
{
    PendienteConfirmacion,
    Confirmada,
    EnPreparacion,
    ListaParaEntrega,
    Entregada,
    Expirada,
    Cancelada,
}
