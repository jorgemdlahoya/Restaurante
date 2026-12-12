using Microsoft.EntityFrameworkCore;
using Npgsql;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Infrastructure.Persistencia;

/// <summary>
/// Bandeja de entrada de WhatsApp (023). Los métodos que atienden a todas las sucursales (webhook y proceso en
/// segundo plano) quitan los filtros globales; <see cref="ObtenerAsync"/> respeta los del contexto.
/// </summary>
public sealed class BandejaWhatsAppRepository(RestauranteDbContext contexto) : IBandejaWhatsAppRepository
{
    public Task<bool> ExisteAsync(string idWhatsApp, CancellationToken ct) =>
        contexto.MensajesEntrantesWhatsApp.IgnoreQueryFilters().AnyAsync(m => m.IdWhatsApp == idWhatsApp, ct);

    public void Agregar(MensajeEntranteWhatsApp mensaje) => contexto.MensajesEntrantesWhatsApp.Add(mensaje);

    public async Task<bool> GuardarCambiosAsync(CancellationToken ct)
    {
        try
        {
            await contexto.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: MensajeEntranteWhatsAppConfiguration.IndiceIdWhatsApp,
        })
        {
            // Este repositorio sólo agrega mensajes: se descarta lo pendiente para no arrastrar el rechazado.
            contexto.ChangeTracker.Clear();
            return false;
        }
    }

    public async Task<IReadOnlyList<MensajeEntranteWhatsApp>> ListarPendientesAsync(int maximo, CancellationToken ct) =>
        await contexto.MensajesEntrantesWhatsApp.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.Estado == EstadoMensajeEntrante.Pendiente)
            .OrderBy(m => m.SucursalId).ThenBy(m => m.Telefono).ThenBy(m => m.FechaEnvio).ThenBy(m => m.RecibidoEn)
            .Take(maximo)
            .ToListAsync(ct);

    public Task<MensajeEntranteWhatsApp?> ObtenerAsync(Guid id, CancellationToken ct) =>
        contexto.MensajesEntrantesWhatsApp.FirstOrDefaultAsync(m => m.Id == id, ct);

    public async Task RegistrarFalloAsync(Guid id, DateTimeOffset ahora, CancellationToken ct)
    {
        var mensaje = await contexto.MensajesEntrantesWhatsApp.IgnoreQueryFilters().FirstOrDefaultAsync(m => m.Id == id, ct);
        if (mensaje is null || mensaje.Estado != EstadoMensajeEntrante.Pendiente)
        {
            return;
        }

        mensaje.RegistrarFallo(ahora);
        await contexto.SaveChangesAsync(ct);
    }
}
