using Microsoft.EntityFrameworkCore;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Impresion;

namespace Restaurante.Infrastructure.Persistencia;

/// <summary>Los filtros globales acotan restaurante, sucursal y borrado lógico (021/RNF-03, RF-06).</summary>
public sealed class DispositivoImpresionRepository(RestauranteDbContext contexto) : IDispositivoImpresionRepository
{
    public async Task<IReadOnlyList<DispositivoImpresion>> ListarAsync(CancellationToken ct) =>
        await contexto.DispositivosImpresion.AsNoTracking()
            .OrderBy(d => d.Nombre).ThenBy(d => d.Id)
            .ToListAsync(ct);

    public Task<DispositivoImpresion?> ObtenerPorIdAsync(Guid id, CancellationToken ct) =>
        contexto.DispositivosImpresion.FirstOrDefaultAsync(d => d.Id == id, ct);

    public Task<bool> ExisteNombreAsync(string nombre, Guid? excepto, CancellationToken ct)
    {
        var normalizado = nombre.Trim().ToLower();
        return contexto.DispositivosImpresion.AsNoTracking()
            .AnyAsync(d => d.Nombre.ToLower() == normalizado && (excepto == null || d.Id != excepto), ct);
    }

    public Task<DispositivoImpresion?> ObtenerPorHuellaAsync(string huella, CancellationToken ct) =>
        contexto.DispositivosImpresion.AsNoTracking().FirstOrDefaultAsync(d => d.HuellaCodigo == huella, ct);

    public async Task<EstacionImpresion> EstacionesAtendidasAsync(Guid sucursalId, CancellationToken ct)
    {
        var estaciones = await contexto.DispositivosImpresion.AsNoTracking()
            .Where(d => d.SucursalId == sucursalId)
            .Select(d => d.Estaciones)
            .ToListAsync(ct);
        return estaciones.Aggregate(EstacionImpresion.Ninguna, (acumulado, e) => acumulado | e);
    }

    public void Agregar(DispositivoImpresion dispositivo) => contexto.DispositivosImpresion.Add(dispositivo);

    public async Task GuardarCambiosAsync(CancellationToken ct)
    {
        try
        {
            await contexto.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConflictoConcurrenciaException(ex);
        }
    }
}
