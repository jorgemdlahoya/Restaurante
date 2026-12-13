using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Features.WhatsApp.Carrito;

/// <summary>
/// Borra los carritos de WhatsApp sin cambios desde hace más de <see cref="CarritoWhatsApp.Vigencia"/> (024/RF-17) en
/// todas las sucursales y responde cuántos borró. Lo envía el proceso en segundo plano de la bandeja, junto con la
/// purga del buzón y como máximo una vez por minuto; no necesita contexto de restaurante ni de sucursal.
/// </summary>
public sealed record PurgarCarritosWhatsAppCommand : IRequest<int>;

public sealed class PurgarCarritosWhatsAppHandler(ICarritoWhatsAppRepository carritos, IReloj reloj)
    : IRequestHandler<PurgarCarritosWhatsAppCommand, int>
{
    public Task<int> Handle(PurgarCarritosWhatsAppCommand request, CancellationToken ct) =>
        carritos.BorrarCaducadosAsync(reloj.Ahora - CarritoWhatsApp.Vigencia, ct);
}
