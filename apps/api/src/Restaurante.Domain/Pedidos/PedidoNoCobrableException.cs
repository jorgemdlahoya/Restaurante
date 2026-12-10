namespace Restaurante.Domain.Pedidos;

/// <summary>El pedido está en un estado en el que ya no (o todavía no) se puede cobrar (017/RF-13).</summary>
public sealed class PedidoNoCobrableException() : Exception("Este pedido ya no se puede cobrar");
