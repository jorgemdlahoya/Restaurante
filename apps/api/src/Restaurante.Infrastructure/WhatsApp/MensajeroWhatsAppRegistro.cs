using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Mensajes;

namespace Restaurante.Infrastructure.WhatsApp;

/// <summary>
/// Mensajero provisional hasta <c>MensajeroWhatsAppBuzon</c> (023/T-07): da el mensaje por enviado y deja en el log sólo
/// la sucursal, el teléfono enmascarado y el tipo de mensaje (Art. 1.5: nunca el teléfono completo ni el texto).
/// </summary>
public sealed class MensajeroWhatsAppRegistro(ILogger<MensajeroWhatsAppRegistro> logger) : IMensajeroWhatsApp
{
    public Task EnviarAsync(
        Guid restauranteId, Guid sucursalId, string telefono, MensajeSalienteWhatsApp mensaje, CancellationToken ct)
    {
        logger.LogInformation(
            "WhatsApp saliente {Tipo} de la sucursal {SucursalId} a {TelefonoEnmascarado}",
            mensaje.GetType().Name, sucursalId, EnviadorWhatsAppRegistro.EnmascararTelefono(telefono));
        return Task.CompletedTask;
    }
}
