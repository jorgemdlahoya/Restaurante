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
        // Conversación, carrito, baja y mensaje comparten el contexto de la operación; cuándo se confirman depende del
        // mensajero (031/RF-10):
        // - Buzón simulado: cada envío hace SaveChanges sobre ese contexto, así que con el primero ya se confirman la
        //   baja, Terminar() y el cambio del carrito (con su último mensaje aplicado, que evita sumar dos veces en un
        //   reintento, 024/RNF-03); estos guardados finales confirman el resto.
        // - Cloud API: enviar no guarda nada; todo se confirma de una vez aquí (salvo lo que ya guarda el cierre del
        //   pedido). Si este guardado fallara, el reintento reharía el mensaje completo y podría repetir la respuesta
        //   (riesgo aceptado: es raro y el estado no queda a medias).
        // Con el contexto compartido el segundo guardado no tiene nada pendiente; si los repositorios no lo
        // compartieran, cada uno guardaría lo suyo.
        await conversaciones.GuardarCambiosAsync(ct);
        await carritos.GuardarCambiosAsync(ct);
    }
}
