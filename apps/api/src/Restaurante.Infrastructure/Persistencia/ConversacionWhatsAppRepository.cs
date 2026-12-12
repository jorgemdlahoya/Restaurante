using Microsoft.EntityFrameworkCore;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Infrastructure.Persistencia;

/// <summary>Los filtros globales acotan restaurante y sucursal del contexto (023/RF-14).</summary>
public sealed class ConversacionWhatsAppRepository(RestauranteDbContext contexto) : IConversacionWhatsAppRepository
{
    public Task<ConversacionWhatsApp?> ObtenerAsync(string telefono, CancellationToken ct) =>
        contexto.ConversacionesWhatsApp.FirstOrDefaultAsync(c => c.Telefono == telefono, ct);

    public void Agregar(ConversacionWhatsApp conversacion) => contexto.ConversacionesWhatsApp.Add(conversacion);

    public Task GuardarCambiosAsync(CancellationToken ct) => contexto.SaveChangesAsync(ct);
}
