namespace Restaurante.Domain.Pedidos;

/// <summary>Se intentó entregar un pedido que aún no está cobrado (017/RF-15).</summary>
public sealed class PedidoSinPagarException() : Exception("Cobra el pedido antes de entregarlo");
