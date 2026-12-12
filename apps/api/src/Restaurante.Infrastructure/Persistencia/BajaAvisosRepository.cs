using Microsoft.EntityFrameworkCore;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Infrastructure.Persistencia;

/// <summary>
/// Bajas de avisos (023/RF-20). Las consultas pasan por el filtro de restaurante; las altas y bajas no guardan:
/// el guardado lo hace quien llama, en la misma transacción que el resto de su operación.
/// </summary>
public sealed class BajaAvisosRepository(RestauranteDbContext contexto) : IBajaAvisosRepository
{
    public Task<bool> EstaDadoDeBajaAsync(Guid sucursalId, string telefono, CancellationToken ct) =>
        contexto.BajasAvisosWhatsApp.AnyAsync(b => b.SucursalId == sucursalId && b.Telefono == telefono, ct);

    public async Task DarDeBajaAsync(
        Guid restauranteId, Guid sucursalId, string telefono, DateTimeOffset ahora, CancellationToken ct)
    {
        var pendiente = contexto.BajasAvisosWhatsApp.Local
            .Any(b => b.SucursalId == sucursalId && b.Telefono == telefono
                && contexto.Entry(b).State == EntityState.Added);
        if (pendiente || await EstaDadoDeBajaAsync(sucursalId, telefono, ct))
        {
            return;
        }

        contexto.BajasAvisosWhatsApp.Add(BajaAvisosWhatsApp.Crear(restauranteId, sucursalId, telefono, ahora));
    }

    public async Task QuitarAsync(Guid sucursalId, string telefono, CancellationToken ct)
    {
        var baja = await contexto.BajasAvisosWhatsApp
            .FirstOrDefaultAsync(b => b.SucursalId == sucursalId && b.Telefono == telefono, ct);
        if (baja is not null)
        {
            contexto.BajasAvisosWhatsApp.Remove(baja);
        }
    }
}
