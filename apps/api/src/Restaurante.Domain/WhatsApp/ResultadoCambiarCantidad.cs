namespace Restaurante.Domain.WhatsApp;

/// <summary>Resultado de cambiar la cantidad de una línea del carrito (027/RF-08, RF-12).</summary>
public enum ResultadoCambiarCantidad
{
    Cambiada,
    SinCambio,
    LineaNoEncontrada,
}
