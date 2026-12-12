using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Abstracciones;

/// <summary>Bandeja de entrada de WhatsApp (023/RF-03, RF-04, RF-07).</summary>
public interface IBandejaWhatsAppRepository
{
    /// <summary>En toda la plataforma (sin filtros): el id de WhatsApp es único globalmente.</summary>
    Task<bool> ExisteAsync(string idWhatsApp, CancellationToken ct);

    void Agregar(MensajeEntranteWhatsApp mensaje);

    /// <summary>
    /// Guarda lo agregado. Devuelve <c>false</c> si violó el índice único de <c>id_whatsapp</c> y deja el contexto limpio.
    /// </summary>
    Task<bool> GuardarCambiosAsync(CancellationToken ct);

    /// <summary>
    /// Pendientes de todos los restaurantes (sin filtros), ordenados por sucursal, teléfono, fecha de envío y recepción.
    /// </summary>
    Task<IReadOnlyList<MensajeEntranteWhatsApp>> ListarPendientesAsync(int maximo, CancellationToken ct);

    /// <summary>Con los filtros del contexto.</summary>
    Task<MensajeEntranteWhatsApp?> ObtenerAsync(Guid id, CancellationToken ct);

    /// <summary>Sin filtros: cuenta un intento fallido (si sigue pendiente) y guarda.</summary>
    Task RegistrarFalloAsync(Guid id, DateTimeOffset ahora, CancellationToken ct);
}
