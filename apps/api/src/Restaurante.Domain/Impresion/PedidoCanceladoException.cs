namespace Restaurante.Domain.Impresion;

/// <summary>El pedido del trabajo se canceló: no se entrega ticket (022/RF-12, RF-13).</summary>
public sealed class PedidoCanceladoException() : Exception(Mensaje)
{
    /// <summary>Texto del error, también usado por la respuesta 409.</summary>
    public const string Mensaje = "El pedido de este trabajo fue cancelado.";
}
