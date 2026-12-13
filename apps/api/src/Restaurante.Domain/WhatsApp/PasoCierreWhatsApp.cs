namespace Restaurante.Domain.WhatsApp;

/// <summary>Paso del cierre del pedido en el carrito de WhatsApp (025/RF-01, RF-05).</summary>
public enum PasoCierreWhatsApp
{
    Ninguno = 0,
    EsperandoNombre = 1,
    ResumenMostrado = 2,
}
