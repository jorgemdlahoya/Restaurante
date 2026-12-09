namespace Restaurante.Domain.Pedidos;

/// <summary>El pedido ya no admite más reenvíos de código (016/RF-10).</summary>
public sealed class ReenviosAgotadosException()
    : Exception("Ya no puedes pedir más códigos para este pedido");
