using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Menu;

namespace Restaurante.WebApi.Tests.Infraestructura;

/// <summary>Almacén de variantes compartido por todas las peticiones de una <see cref="FabricaApi"/>, sin filtrar.</summary>
public sealed class AlmacenVariantes
{
    public List<Variante> Variantes { get; } = new();
}

/// <summary>
/// Repositorio por petición que emula el filtro global de EF: sólo ve las variantes del
/// <see cref="IContextoRestaurante"/> de la petición y no eliminadas. El contexto se lee en cada consulta
/// porque el middleware lo fija después de crear el ámbito.
/// </summary>
public sealed class VarianteRepositoryEnMemoria(AlmacenVariantes almacen, IContextoRestaurante contexto)
    : IVarianteRepository
{
    private IEnumerable<Variante> Visibles =>
        almacen.Variantes.Where(v => v.RestauranteId == contexto.RestauranteId && v.EliminadaEn is null);

    public Task<Variante?> ObtenerPorIdAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(Visibles.FirstOrDefault(v => v.Id == id));

    public Task<IReadOnlyList<Variante>> ListarPorPlatilloAsync(Guid platilloId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Variante>>(Visibles.Where(v => v.PlatilloId == platilloId)
            .OrderBy(v => v.Precio).ThenBy(v => v.Nombre, StringComparer.Ordinal).ThenBy(v => v.Id).ToList());

    public Task<IReadOnlyList<Variante>> ListarParaModificarAsync(Guid platilloId, CancellationToken ct) =>
        ListarPorPlatilloAsync(platilloId, ct);

    public Task<bool> ExisteNombreAsync(Guid platilloId, string nombreNormalizado, Guid? excluirId, CancellationToken ct) =>
        Task.FromResult(Visibles.Any(v =>
            v.PlatilloId == platilloId && v.Id != excluirId && v.NombreNormalizado == nombreNormalizado));

    public Task<bool> ExisteSkuAsync(string skuNormalizado, Guid? excluirId, CancellationToken ct) =>
        Task.FromResult(Visibles.Any(v => v.Id != excluirId && v.SkuNormalizado == skuNormalizado));

    public Task<int> ContarPorPlatilloAsync(Guid platilloId, CancellationToken ct) =>
        Task.FromResult(Visibles.Count(v => v.PlatilloId == platilloId));

    public void Agregar(Variante variante) => almacen.Variantes.Add(variante);

    public Task GuardarCambiosAsync(CancellationToken ct) => Task.CompletedTask;
}
