using MediatR;
using Restaurante.Application.Abstracciones;

namespace Restaurante.Application.Features.WhatsApp.Buzon;

/// <summary>
/// Borra del buzón simulado los mensajes anteriores a <c>ahora − 24 h</c> en todas las sucursales (023/RF-26) y responde
/// cuántos borró. Lo envía el proceso en segundo plano de la bandeja, como máximo una vez por minuto.
/// </summary>
public sealed record PurgarBuzonWhatsAppCommand : IRequest<int>
{
    public static readonly TimeSpan Retencion = TimeSpan.FromHours(24);
}

public sealed class PurgarBuzonWhatsAppHandler(IBuzonWhatsAppRepository buzon, IReloj reloj)
    : IRequestHandler<PurgarBuzonWhatsAppCommand, int>
{
    public Task<int> Handle(PurgarBuzonWhatsAppCommand request, CancellationToken ct) =>
        buzon.PurgarAnterioresAsync(reloj.Ahora - PurgarBuzonWhatsAppCommand.Retencion, ct);
}
