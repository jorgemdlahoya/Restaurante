namespace Restaurante.Application.Features.WhatsApp.Recepcion;

/// <summary>
/// Configuración del webhook de WhatsApp (023/RF-08). <paramref name="TokenVerificacion"/> es <c>WHATSAPP_VERIFY_TOKEN</c> y
/// <paramref name="SecretoApp"/> es <c>WHATSAPP_APP_SECRET</c>; sin ambos el webhook no existe (404).
/// </summary>
public sealed record OpcionesWebhookWhatsApp(string? TokenVerificacion, string? SecretoApp)
{
    public bool Habilitado => !string.IsNullOrWhiteSpace(TokenVerificacion) && !string.IsNullOrWhiteSpace(SecretoApp);
}
