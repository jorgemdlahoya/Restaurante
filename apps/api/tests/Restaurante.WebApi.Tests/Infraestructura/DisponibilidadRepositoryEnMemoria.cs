using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Disponibilidad;
using Restaurante.Domain.Menu;

namespace Restaurante.WebApi.Tests.Infraestructura;

/// <summary>Almacén de marcas de agotado compartido por todas las peticiones de una <see cref="FabricaApi"/>, sin filtrar.</summary>
public sealed class AlmacenDisponibilidad
{
    public List<PlatilloAgotado> Platillos { get; } = new();

    public List<VarianteAgotada> Variantes { get; } = new();
}

/// <summary>
/// Repositorio por petición que emula <c>DisponibilidadRepository</c>: el menú y las marcas se ven filtrados por el
/// restaurante y la sucursal del contexto (que el middleware fija después de crear el ámbito, por eso se leen en
/// cada consulta); los <c>…ParaModificar</c> ven las marcas de todas las sucursales del restaurante.
/// </summary>
public sealed class DisponibilidadRepositoryEnMemoria(
    AlmacenDisponibilidad almacen,
    AlmacenCategorias categorias,
    AlmacenPlatillos platillos,
    AlmacenVariantes variantes,
    IContextoRestaurante contextoRestaurante,
    IContextoSucursal contextoSucursal) : IDisponibilidadRepository
{
    private IEnumerable<PlatilloAgotado> PlatillosVisibles => almacen.Platillos
        .Where(m => m.RestauranteId == contextoRestaurante.RestauranteId && m.SucursalId == contextoSucursal.SucursalId);

    private IEnumerable<VarianteAgotada> VariantesVisibles => almacen.Variantes
        .Where(m => m.RestauranteId == contextoRestaurante.RestauranteId && m.SucursalId == contextoSucursal.SucursalId);

    public Task<MenuSucursal> CargarMenuALaVentaAsync(CancellationToken ct)
    {
        var restauranteId = contextoRestaurante.RestauranteId;
        var cats = categorias.Categorias
            .Where(c => c.RestauranteId == restauranteId && c.EliminadaEn is null && c.Activa).ToList();
        var catIds = cats.Select(c => c.Id).ToHashSet();
        var plats = platillos.Platillos
            .Where(p => p.RestauranteId == restauranteId && p.EliminadaEn is null && p.Activo && catIds.Contains(p.CategoriaId))
            .ToList();
        var platIds = plats.Select(p => p.Id).ToHashSet();
        var vars = variantes.Variantes
            .Where(v => v.RestauranteId == restauranteId && v.EliminadaEn is null && v.Activa && platIds.Contains(v.PlatilloId))
            .ToList();
        return Task.FromResult(new MenuSucursal(cats, plats, vars));
    }

    public Task<IReadOnlySet<Guid>> ListarPlatillosAgotadosAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlySet<Guid>>(PlatillosVisibles.Select(m => m.PlatilloId).ToHashSet());

    public Task<IReadOnlySet<Guid>> ListarVariantesAgotadasAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlySet<Guid>>(VariantesVisibles.Select(m => m.VarianteId).ToHashSet());

    public Task<PlatilloAgotado?> ObtenerPlatilloAgotadoAsync(Guid platilloId, CancellationToken ct) =>
        Task.FromResult(PlatillosVisibles.FirstOrDefault(m => m.PlatilloId == platilloId));

    public Task<VarianteAgotada?> ObtenerVarianteAgotadaAsync(Guid varianteId, CancellationToken ct) =>
        Task.FromResult(VariantesVisibles.FirstOrDefault(m => m.VarianteId == varianteId));

    public Task<IReadOnlyList<PlatilloAgotado>> ListarMarcasDePlatilloParaModificarAsync(Guid platilloId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PlatilloAgotado>>(almacen.Platillos
            .Where(m => m.RestauranteId == contextoRestaurante.RestauranteId && m.PlatilloId == platilloId).ToList());

    public Task<IReadOnlyList<VarianteAgotada>> ListarMarcasDeVariantesParaModificarAsync(
        IReadOnlyCollection<Guid> varianteIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<VarianteAgotada>>(almacen.Variantes
            .Where(m => m.RestauranteId == contextoRestaurante.RestauranteId && varianteIds.Contains(m.VarianteId)).ToList());

    public void Agregar(PlatilloAgotado marca) => almacen.Platillos.Add(marca);

    public void Agregar(VarianteAgotada marca) => almacen.Variantes.Add(marca);

    public void Quitar(PlatilloAgotado marca) => almacen.Platillos.Remove(marca);

    public void Quitar(VarianteAgotada marca) => almacen.Variantes.Remove(marca);

    public Task GuardarCambiosAsync(CancellationToken ct) => Task.CompletedTask;
}
