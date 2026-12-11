namespace Restaurante.Application.Features.Tablero.Cancelacion;

/// <summary>
/// Texto del motivo de cancelación que se guarda en el pedido y se escribe en el WhatsApp (018/RF-04, RF-10). Con
/// <see cref="MotivoCancelacion.Otro"/> es el detalle recortado.
/// </summary>
public static class TextosMotivoCancelacion
{
    public static string Texto(MotivoCancelacion motivo, string? detalle) => motivo switch
    {
        MotivoCancelacion.IngredienteAgotado => "Se agotó un ingrediente",
        MotivoCancelacion.PedidoCliente => "El cliente lo pidió",
        MotivoCancelacion.Duplicado => "Pedido duplicado",
        MotivoCancelacion.SucursalNoAtiende => "La sucursal no puede atenderlo",
        MotivoCancelacion.Otro => (detalle ?? string.Empty).Trim(),
        _ => throw new ArgumentOutOfRangeException(nameof(motivo), motivo, "Motivo de cancelación desconocido."),
    };

    /// <summary>Mensaje de WhatsApp al cliente (018/RF-10).</summary>
    public static string Mensaje(int numero, string motivo) =>
        $"Tu pedido #{numero} fue cancelado. Motivo: {motivo.TrimEnd('.')}.";
}
