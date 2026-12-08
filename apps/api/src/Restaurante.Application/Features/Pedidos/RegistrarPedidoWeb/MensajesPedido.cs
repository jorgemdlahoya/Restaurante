namespace Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;

/// <summary>Mensajes de error del registro del pedido web (015). Los del nombre y el teléfono viven en el dominio.</summary>
public static class MensajesPedido
{
    public const string PedidoCambio = "El pedido cambió";
    public const string SinConsentimiento = "Debes aceptar el Aviso de Privacidad";
    public const string SinLineas = "Agrega al menos un platillo";
    public const string CantidadFueraDeRango = "La cantidad debe estar entre 1 y 99";
    public const string LineasRepetidas = "Hay platillos repetidos con la misma configuración";
    public const string ClaveObligatoria = "La clave del pedido es obligatoria";
    public const string VarianteObligatoria = "El platillo es obligatorio";
    public const string PrecioObligatorio = "El precio unitario es obligatorio";
    public const string LineaNula = "La línea del pedido es obligatoria";
    public const string AvisoNoDisponible = "Aviso de privacidad no disponible";
}
