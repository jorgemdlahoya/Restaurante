using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Features.WhatsApp.Recepcion;

/// <summary>Un mensaje leído de la notificación de Meta (023/RF-03).</summary>
public sealed record MensajeRecibidoWhatsApp(
    string IdWhatsApp,
    string PhoneNumberId,
    string WaId,
    DateTimeOffset FechaEnvio,
    TipoMensajeEntrante Tipo,
    string? Texto,
    string? IdRespuesta);
