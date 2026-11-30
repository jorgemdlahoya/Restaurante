using Microsoft.EntityFrameworkCore;
using Npgsql;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Disponibilidad;
using Restaurante.Domain.Menu;

namespace Restaurante.Infrastructure.Persistencia;

/// <summary>
/// Los filtros globales limitan el menú al restaurante del contexto (sin eliminados) y las marcas a la sucursal del
/// contexto. Los dos <c>…ParaModificar</c> ignoran el filtro de sucursal (010/RF-07) y vuelven a acotar a mano al
/// restaurante del contexto: nunca devuelven marcas de otro restaurante.
/// </summary>
public sealed class DisponibilidadRepository(RestauranteDbContext contexto, IContextoRestaurante restaurante)
    : IDisponibilidadRepository
{
    public async Task<MenuSucursal> CargarMenuALaVentaAsync(CancellationToken ct)
    {
        // Sin ORDER BY: el caso de uso ordena. Tres consultas encadenadas, sin seguimiento.
        var categorias = await contexto.Categorias.AsNoTracking().Where(c => c.Activa).ToListAsync(ct);
        var categoriaIds = categorias.Select(c => c.Id).ToList();
        var platillos = await contexto.Platillos.AsNoTracking()
            .Where(p => p.Activo && categoriaIds.Contains(p.CategoriaId))
            .ToListAsync(ct);
        var platilloIds = platillos.Select(p => p.Id).ToList();
        var variantes = await contexto.Variantes.AsNoTracking()
            .Where(v => v.Activa && platilloIds.Contains(v.PlatilloId))
            .ToListAsync(ct);
        return new MenuSucursal(categorias, platillos, variantes);
    }

    public async Task<IReadOnlySet<Guid>> ListarPlatillosAgotadosAsync(CancellationToken ct) =>
        (await contexto.PlatillosAgotados.AsNoTracking().Select(m => m.PlatilloId).ToListAsync(ct)).ToHashSet();

    public async Task<IReadOnlySet<Guid>> ListarVariantesAgotadasAsync(CancellationToken ct) =>
        (await contexto.VariantesAgotadas.AsNoTracking().Select(m => m.VarianteId).ToListAsync(ct)).ToHashSet();

    public Task<PlatilloAgotado?> ObtenerPlatilloAgotadoAsync(Guid platilloId, CancellationToken ct) =>
        contexto.PlatillosAgotados.FirstOrDefaultAsync(m => m.PlatilloId == platilloId, ct);

    public Task<VarianteAgotada?> ObtenerVarianteAgotadaAsync(Guid varianteId, CancellationToken ct) =>
        contexto.VariantesAgotadas.FirstOrDefaultAsync(m => m.VarianteId == varianteId, ct);

    public async Task<IReadOnlyList<PlatilloAgotado>> ListarMarcasDePlatilloParaModificarAsync(
        Guid platilloId, CancellationToken ct)
    {
        var restauranteId = restaurante.RestauranteId;
        return await contexto.PlatillosAgotados.IgnoreQueryFilters()
            .Where(m => m.RestauranteId == restauranteId && m.PlatilloId == platilloId)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<VarianteAgotada>> ListarMarcasDeVariantesParaModificarAsync(
        IReadOnlyCollection<Guid> varianteIds, CancellationToken ct)
    {
        var restauranteId = restaurante.RestauranteId;
        var ids = varianteIds.ToList();
        return await contexto.VariantesAgotadas.IgnoreQueryFilters()
            .Where(m => m.RestauranteId == restauranteId && ids.Contains(m.VarianteId))
            .ToListAsync(ct);
    }

    public void Agregar(PlatilloAgotado marca) => contexto.PlatillosAgotados.Add(marca);

    public void Agregar(VarianteAgotada marca) => contexto.VariantesAgotadas.Add(marca);

    public void Quitar(PlatilloAgotado marca) => contexto.PlatillosAgotados.Remove(marca);

    public void Quitar(VarianteAgotada marca) => contexto.VariantesAgotadas.Remove(marca);

    /// <summary>
    /// Guarda. Si dos peticiones marcan a la vez lo mismo, la segunda choca con la clave primaria: la marca ya existe,
    /// que es el estado pedido, así que se trata como éxito (idempotencia, 010/RF-02 y RF-03). Lo mismo si dos
    /// peticiones quitan a la vez la misma marca: el segundo borrado afecta 0 filas y la marca ya no existe. Cualquier
    /// otro error, o cualquier otro cambio pendiente además de las marcas, se relanza.
    /// </summary>
    public async Task GuardarCambiosAsync(CancellationToken ct)
    {
        try
        {
            await contexto.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (EsMarcaDuplicada(ex) && SoloHayMarcas(EntityState.Added))
        {
            // Sólo había marcas por agregar: se desenganchan para no dejar el contexto sucio.
            DesengancharMarcas(EntityState.Added);
        }
        catch (DbUpdateConcurrencyException) when (SoloHayMarcas(EntityState.Deleted))
        {
            // Sólo había marcas por borrar y otra petición ya las borró: el estado pedido ya se cumple.
            DesengancharMarcas(EntityState.Deleted);
        }
    }

    /// <summary>
    /// SaveChanges es una transacción única: si había otros cambios además de las marcas, se habrían revertido, así
    /// que absorber el error los perdería en silencio. Sólo se absorbe si lo pendiente son marcas en el estado dado
    /// (y hay al menos una).
    /// </summary>
    private bool SoloHayMarcas(EntityState estado) =>
        contexto.ChangeTracker.Entries().All(e => e.State switch
        {
            EntityState.Unchanged or EntityState.Detached => true,
            _ when e.State == estado => e.Entity is PlatilloAgotado or VarianteAgotada,
            _ => false,
        });

    private void DesengancharMarcas(EntityState estado)
    {
        foreach (var entrada in contexto.ChangeTracker.Entries().Where(e => e.State == estado).ToList())
        {
            entrada.State = EntityState.Detached;
        }
    }

    private static bool EsMarcaDuplicada(DbUpdateException ex) =>
        ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: PlatilloAgotadoConfiguration.ClavePrimaria or VarianteAgotadaConfiguration.ClavePrimaria,
        };
}
