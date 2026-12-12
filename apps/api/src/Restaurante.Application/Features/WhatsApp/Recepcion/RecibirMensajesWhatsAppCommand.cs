using MediatR;
using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Features.WhatsApp.Recepcion;

/// <summary>Guarda en la bandeja los mensajes de una notificación de Meta; devuelve cuántos guardó (023/RF-03..RF-06).</summary>
public sealed record RecibirMensajesWhatsAppCommand(string CuerpoJson) : IRequest<int>;

public sealed class RecibirMensajesWhatsAppHandler(
    IBandejaWhatsAppRepository bandeja,
    ISucursalRepository sucursales,
    IReloj reloj,
    ILogger<RecibirMensajesWhatsAppHandler> log) : IRequestHandler<RecibirMensajesWhatsAppCommand, int>
{
    private const int MaxTexto = 4096;
    private const int MaxIdRespuesta = 200;
    private const int MaxIdWhatsApp = 128;

    public async Task<int> Handle(RecibirMensajesWhatsAppCommand request, CancellationToken ct)
    {
        var guardados = 0;
        var sucursalesPorNumero = new Dictionary<string, SucursalDeWhatsApp?>();

        // Mensaje por mensaje: una violación del índice único limpia el contexto y no debe perder los nuevos (Foco 1).
        foreach (var recibido in LectorNotificacionWhatsApp.Leer(request.CuerpoJson, log))
        {
            // Un id más largo que la columna (varchar(128)) haría fallar el guardado y envenenaría el lote entero.
            if (recibido.IdWhatsApp.Length > MaxIdWhatsApp)
            {
                log.LogWarning(
                    "Mensaje de WhatsApp con un id demasiado largo para el phone_number_id {PhoneNumberId}; se descarta.",
                    recibido.PhoneNumberId);
                continue;
            }

            if (!sucursalesPorNumero.TryGetValue(recibido.PhoneNumberId, out var sucursal))
            {
                sucursal = await sucursales.ObtenerPorPhoneNumberIdAsync(recibido.PhoneNumberId, ct);
                sucursalesPorNumero[recibido.PhoneNumberId] = sucursal;
            }

            if (sucursal is null)
            {
                log.LogWarning(
                    "Mensaje de WhatsApp {IdWhatsApp} para un phone_number_id {PhoneNumberId} desconocido; se descarta.",
                    recibido.IdWhatsApp, recibido.PhoneNumberId);
                continue;
            }

            var telefono = TelefonoWhatsApp.Normalizar(recibido.WaId);
            if (telefono is null)
            {
                log.LogWarning(
                    "Mensaje de WhatsApp {IdWhatsApp} de un remitente que no es un teléfono mexicano; se descarta.",
                    recibido.IdWhatsApp);
                continue;
            }

            if (await bandeja.ExisteAsync(recibido.IdWhatsApp, ct))
            {
                continue;
            }

            var tipo = recibido.Tipo;
            var idRespuesta = recibido.IdRespuesta;
            if (idRespuesta is { Length: > MaxIdRespuesta })
            {
                tipo = TipoMensajeEntrante.Otro;
                idRespuesta = null;
            }

            var texto = Recortar(recibido.Texto);
            bandeja.Agregar(MensajeEntranteWhatsApp.Crear(
                sucursal.RestauranteId, sucursal.SucursalId, recibido.IdWhatsApp, telefono, recibido.FechaEnvio,
                tipo, texto, idRespuesta, reloj.Ahora));

            if (await bandeja.GuardarCambiosAsync(ct))
            {
                guardados++;
            }
        }

        return guardados;
    }

    /// <summary>Recorta a <see cref="MaxTexto"/> sin partir un par sustituto (un surrogate suelto no es UTF-8 válido).</summary>
    private static string? Recortar(string? texto)
    {
        if (texto is not { Length: > MaxTexto })
        {
            return texto;
        }

        var largo = char.IsHighSurrogate(texto[MaxTexto - 1]) ? MaxTexto - 1 : MaxTexto;
        return texto[..largo];
    }
}
