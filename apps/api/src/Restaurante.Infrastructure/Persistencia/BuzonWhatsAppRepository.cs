using Microsoft.EntityFrameworkCore;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Infrastructure.Persistencia;

/// <summary>Buzón simulado (023/RF-24, RF-26): la consulta y la purga atienden a todas las sucursales, sin filtros.</summary>
public sealed class BuzonWhatsAppRepository(RestauranteDbContext contexto) : IBuzonWhatsAppRepository
{
    public void Agregar(MensajeBuzonWhatsApp mensaje) => contexto.MensajesBuzonWhatsApp.Add(mensaje);

    public Task GuardarCambiosAsync(CancellationToken ct) => contexto.SaveChangesAsync(ct);

    public async Task<IReadOnlyList<MensajeBuzonWhatsApp>> ListarPorTelefonoAsync(string telefono, CancellationToken ct) =>
        await contexto.MensajesBuzonWhatsApp.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.Telefono == telefono)
            .OrderBy(m => m.CreadoEn)
            .ToListAsync(ct);

    public Task<int> PurgarAnterioresAsync(DateTimeOffset limite, CancellationToken ct) =>
        contexto.MensajesBuzonWhatsApp.IgnoreQueryFilters().Where(m => m.CreadoEn < limite).ExecuteDeleteAsync(ct);
}
