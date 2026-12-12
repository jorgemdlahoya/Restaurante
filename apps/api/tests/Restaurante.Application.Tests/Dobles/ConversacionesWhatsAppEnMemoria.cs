using Restaurante.Application.Abstracciones;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Tests.Dobles;

/// <summary>Conversaciones de WhatsApp en memoria (una por teléfono, como lo acota el filtro de sucursal).</summary>
public sealed class ConversacionesWhatsAppEnMemoria : IConversacionWhatsAppRepository
{
    public List<ConversacionWhatsApp> Conversaciones { get; } = new();

    public int GuardadosLlamados { get; private set; }

    public Task<ConversacionWhatsApp?> ObtenerAsync(string telefono, CancellationToken ct) =>
        Task.FromResult(Conversaciones.FirstOrDefault(c => c.Telefono == telefono));

    public void Agregar(ConversacionWhatsApp conversacion) => Conversaciones.Add(conversacion);

    public Task GuardarCambiosAsync(CancellationToken ct)
    {
        GuardadosLlamados++;
        return Task.CompletedTask;
    }
}
