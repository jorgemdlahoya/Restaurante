using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Mensajes;

namespace Restaurante.Application.Tests.Dobles;

/// <summary>Mensajero que sólo anota lo que el bot habría enviado.</summary>
public sealed class MensajeroWhatsAppEspia : IMensajeroWhatsApp
{
    public List<(Guid RestauranteId, Guid SucursalId, string Telefono, MensajeSalienteWhatsApp Mensaje)> Enviados { get; } = new();

    public IReadOnlyList<MensajeSalienteWhatsApp> Mensajes => Enviados.Select(e => e.Mensaje).ToList();

    public Task EnviarAsync(
        Guid restauranteId, Guid sucursalId, string telefono, MensajeSalienteWhatsApp mensaje, CancellationToken ct)
    {
        Enviados.Add((restauranteId, sucursalId, telefono, mensaje));
        return Task.CompletedTask;
    }
}
