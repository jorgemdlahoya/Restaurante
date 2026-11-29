using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Tests.Dobles;

/// <summary>
/// Repositorio en memoria que emula el filtro global de EF: sólo ve las variantes del restaurante del
/// contexto y no eliminadas. <see cref="Variantes"/> expone el almacén completo.
/// </summary>
public sealed class VarianteRepositoryEnMemoria(IContextoRestaurante? contexto = null) : IVarianteRepository
{
    private readonly Guid? _restauranteId = contexto?.RestauranteId;

    public List<Variante> Variantes { get; } = new();

    public int GuardadosLlamados { get; private set; }

    private IEnumerable<Variante> Visibles =>
        Variantes.Where(v => v.RestauranteId == _restauranteId && v.EliminadaEn is null);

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

    public void Agregar(Variante variante) => Variantes.Add(variante);

    public Task GuardarCambiosAsync(CancellationToken ct)
    {
        GuardadosLlamados++;
        return Task.CompletedTask;
    }
}
