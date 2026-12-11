using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Impresion;

namespace Restaurante.WebApi.Tests.Infraestructura;

/// <summary>Almacén común de impresoras y trabajos de impresión (021), compartido por todas las peticiones de una fábrica.</summary>
public sealed class AlmacenImpresion
{
    public List<DispositivoImpresion> Dispositivos { get; } = new();

    public List<TrabajoImpresion> Trabajos { get; } = new();
}

/// <summary>
/// Doble por petición de <see cref="IDispositivoImpresionRepository"/> que emula los filtros globales de EF
/// (restaurante, sucursal y <c>EliminadaEn</c>); el contexto se lee en cada consulta porque los middlewares lo
/// fijan después de crear el ámbito.
/// </summary>
public sealed class DispositivoImpresionRepositoryEnMemoria(
    AlmacenImpresion almacen, IContextoRestaurante restaurante, IContextoSucursal sucursal) : IDispositivoImpresionRepository
{
    private IEnumerable<DispositivoImpresion> Visibles => almacen.Dispositivos.Where(d =>
        d.EliminadaEn is null && d.RestauranteId == restaurante.RestauranteId && d.SucursalId == sucursal.SucursalId);

    public Task<IReadOnlyList<DispositivoImpresion>> ListarAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<DispositivoImpresion>>([.. Visibles]);

    public Task<DispositivoImpresion?> ObtenerPorIdAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(Visibles.FirstOrDefault(d => d.Id == id));

    public Task<bool> ExisteNombreAsync(string nombre, Guid? excepto, CancellationToken ct) =>
        Task.FromResult(Visibles.Any(d =>
            d.Id != excepto && string.Equals(d.Nombre, nombre, StringComparison.OrdinalIgnoreCase)));

    public Task<DispositivoImpresion?> ObtenerPorHuellaAsync(string huella, CancellationToken ct) =>
        Task.FromResult(Visibles.FirstOrDefault(d => d.HuellaCodigo == huella));

    public Task<EstacionImpresion> EstacionesAtendidasAsync(Guid sucursalId, CancellationToken ct)
    {
        var union = EstacionImpresion.Ninguna;
        foreach (var d in almacen.Dispositivos.Where(d =>
                     d.EliminadaEn is null && d.RestauranteId == restaurante.RestauranteId && d.SucursalId == sucursalId))
        {
            union |= d.Estaciones;
        }

        return Task.FromResult(union);
    }

    public void Agregar(DispositivoImpresion dispositivo) => almacen.Dispositivos.Add(dispositivo);

    public Task GuardarCambiosAsync(CancellationToken ct) => Task.CompletedTask;
}

/// <summary>Doble por petición de <see cref="ITrabajoImpresionRepository"/> con el filtro de restaurante y sucursal.</summary>
public sealed class TrabajoImpresionRepositoryEnMemoria(
    AlmacenImpresion almacen, IContextoRestaurante restaurante, IContextoSucursal sucursal) : ITrabajoImpresionRepository
{
    private IEnumerable<TrabajoImpresion> Visibles => almacen.Trabajos.Where(t =>
        t.RestauranteId == restaurante.RestauranteId && t.SucursalId == sucursal.SucursalId);

    public Task<IReadOnlyList<TrabajoImpresion>> ListarPorEstacionesAsync(EstacionImpresion estaciones, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<TrabajoImpresion>>(
            [.. Visibles
                .Where(t => t.Estado != EstadoTrabajoImpresion.Impreso && (t.Estacion & estaciones) != EstacionImpresion.Ninguna)
                .OrderBy(t => t.CreadoEn)
                .ThenBy(t => t.Id)]);

    public Task<TrabajoImpresion?> ObtenerPorIdAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(Visibles.FirstOrDefault(t => t.Id == id));

    public void Agregar(TrabajoImpresion trabajo) => almacen.Trabajos.Add(trabajo);

    public Task GuardarCambiosAsync(CancellationToken ct) => Task.CompletedTask;
}
