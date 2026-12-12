using Restaurante.Application.Features.WhatsApp.Mensajes;

namespace Restaurante.Application.Abstracciones;

/// <summary>Entrega un mensaje saliente del bot de WhatsApp al cliente desde el número de una sucursal.</summary>
public interface IMensajeroWhatsApp
{
    Task EnviarAsync(Guid restauranteId, Guid sucursalId, string telefono, MensajeSalienteWhatsApp mensaje, CancellationToken ct);
}
