using Restaurante.Domain.Sucursales;

namespace Restaurante.Application.Features.WhatsApp.Avisos;

/// <summary>
/// Sucursal desde la que sale un aviso: su número visible y, si está dada de alta en la Cloud API, su
/// <c>PhoneNumberId</c> (031).
/// </summary>
public sealed record OrigenWhatsApp(Guid SucursalId, string NumeroVisible, string? PhoneNumberId)
{
    public static OrigenWhatsApp De(Sucursal sucursal) => new(sucursal.Id, sucursal.WhatsApp, sucursal.PhoneNumberId);
}
