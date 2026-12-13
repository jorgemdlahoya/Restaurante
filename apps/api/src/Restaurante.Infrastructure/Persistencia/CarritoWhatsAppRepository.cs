using Microsoft.EntityFrameworkCore;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Infrastructure.Persistencia;

/// <summary>Los filtros globales acotan restaurante y sucursal del contexto (024/RF-16); la purga no los usa.</summary>
public sealed class CarritoWhatsAppRepository(RestauranteDbContext contexto) : ICarritoWhatsAppRepository
{
    private const int TamanoLote = 500;

    public Task<CarritoWhatsApp?> ObtenerAsync(string telefono, CancellationToken ct) =>
        contexto.CarritosWhatsApp
            .Include(c => c.Lineas.OrderBy(l => l.Orden))
            .FirstOrDefaultAsync(c => c.Telefono == telefono, ct);

    public void Agregar(CarritoWhatsApp carrito) => contexto.CarritosWhatsApp.Add(carrito);

    public void Quitar(CarritoWhatsApp carrito) => contexto.CarritosWhatsApp.Remove(carrito);

    public async Task<int> BorrarCaducadosAsync(DateTimeOffset limite, CancellationToken ct)
    {
        var total = 0;
        while (true)
        {
            var ids = await contexto.CarritosWhatsApp.IgnoreQueryFilters()
                .Where(c => c.UltimoCambio < limite)
                .OrderBy(c => c.UltimoCambio)
                .Select(c => c.Id)
                .Take(TamanoLote)
                .ToListAsync(ct);
            if (ids.Count == 0)
            {
                return total;
            }

            // Las líneas caen por la clave foránea en cascada.
            total += await contexto.CarritosWhatsApp.IgnoreQueryFilters()
                .Where(c => ids.Contains(c.Id))
                .ExecuteDeleteAsync(ct);
        }
    }

    public Task GuardarCambiosAsync(CancellationToken ct) => contexto.SaveChangesAsync(ct);
}
