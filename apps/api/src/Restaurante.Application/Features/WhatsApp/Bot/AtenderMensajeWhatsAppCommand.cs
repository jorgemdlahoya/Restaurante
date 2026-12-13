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
    ICarritoWhatsAppRepository carritos,
    IReloj reloj) : IRequestHandler<AtenderMensajeWhatsAppCommand>
{
    public async Task Handle(AtenderMensajeWhatsAppCommand request, CancellationToken ct)
    {
        var mensaje = await bandeja.ObtenerAsync(request.MensajeId, ct);
        // Fuera del ámbito del contexto (restaurante y sucursal del mensaje) no se puede atender: falla de forma visible
        // para que el procesador cuente el intento, y no queda Pendiente en silencio rompiendo el orden (RF-07).
        // Sólo el id: nunca teléfonos ni textos (Art. 1.5).
        if (mensaje is null)
        {
            throw new InvalidOperationException(
                $"El mensaje {request.MensajeId} de la bandeja de WhatsApp no existe en el ámbito del contexto.");
        }

        if (mensaje.Estado != Domain.WhatsApp.EstadoMensajeEntrante.Pendiente)
        {
            return;
        }

        await bot.AtenderAsync(mensaje, ct);

        mensaje.MarcarProcesado(reloj.Ahora);
        // Conversación, carrito, baja y mensaje comparten el contexto de la operación, pero no hay un único guardado:
        // cada envío del buzón hace SaveChanges sobre ese mismo contexto, y con el primero se confirman la baja,
        // Terminar() y el cambio del carrito (con su último mensaje aplicado, que evita sumar dos veces en un reintento,
        // 024/RNF-03). Estos guardados finales confirman el resto; con el contexto compartido el segundo no tiene nada
        // pendiente, y si los repositorios no lo compartieran cada uno guardaría lo suyo.
        await conversaciones.GuardarCambiosAsync(ct);
        await carritos.GuardarCambiosAsync(ct);
    }
}
