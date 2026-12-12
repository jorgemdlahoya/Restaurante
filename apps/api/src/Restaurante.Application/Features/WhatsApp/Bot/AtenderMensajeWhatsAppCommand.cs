using MediatR;
using Restaurante.Application.Abstracciones;

namespace Restaurante.Application.Features.WhatsApp.Bot;

/// <summary>
/// Atiende un mensaje de la bandeja (023/RF-07). Se envía dentro de un ámbito con el restaurante y la sucursal del
/// mensaje ya fijados. Una excepción se propaga: el procesador registra el fallo.
/// </summary>
public sealed record AtenderMensajeWhatsAppCommand(Guid MensajeId) : IRequest;

public sealed class AtenderMensajeWhatsAppHandler(
    IBandejaWhatsAppRepository bandeja,
    BotMenuWhatsApp bot,
    IConversacionWhatsAppRepository conversaciones,
    IReloj reloj) : IRequestHandler<AtenderMensajeWhatsAppCommand>
{
    public async Task Handle(AtenderMensajeWhatsAppCommand request, CancellationToken ct)
    {
        var mensaje = await bandeja.ObtenerAsync(request.MensajeId, ct);
        if (mensaje is null || mensaje.Estado != Domain.WhatsApp.EstadoMensajeEntrante.Pendiente)
        {
            return;
        }

        await bot.AtenderAsync(mensaje, ct);

        mensaje.MarcarProcesado(reloj.Ahora);
        // Un solo guardado: conversación, baja y mensaje comparten el contexto de la operación.
        await conversaciones.GuardarCambiosAsync(ct);
    }
}
