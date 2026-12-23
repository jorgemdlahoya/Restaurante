using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Infrastructure.WhatsApp;

/// <summary>
/// Mensajero simulado (023/RF-24): en lugar de llamar a la Cloud API, guarda cada mensaje en el buzón con el mismo
/// JSON que se enviaría a <c>/messages</c> (<c>to</c> es el teléfono sin <c>+</c>), armado por
/// <see cref="SerializadorMensajeWhatsApp"/> igual que en el mensajero real (031/RF-08). Guarda en el momento.
/// </summary>
public sealed class MensajeroWhatsAppBuzon(IBuzonWhatsAppRepository buzon, IReloj reloj) : IMensajeroWhatsApp
{
    public async Task EnviarAsync(
        Guid restauranteId, Guid sucursalId, string telefono, MensajeSalienteWhatsApp mensaje, CancellationToken ct)
    {
        var tipo = SerializadorMensajeWhatsApp.Tipo(mensaje);

        buzon.Agregar(MensajeBuzonWhatsApp.Crear(
            restauranteId, sucursalId, telefono, tipo, SerializadorMensajeWhatsApp.Serializar(telefono, mensaje),
            reloj.Ahora));
        await buzon.GuardarCambiosAsync(ct);
    }
}
