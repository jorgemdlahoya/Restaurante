using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Abstracciones;

/// <summary>Conversaciones de la sucursal del contexto (023/RF-14).</summary>
public interface IConversacionWhatsAppRepository
{
    Task<ConversacionWhatsApp?> ObtenerAsync(string telefono, CancellationToken ct);

    void Agregar(ConversacionWhatsApp conversacion);

    Task GuardarCambiosAsync(CancellationToken ct);
}
