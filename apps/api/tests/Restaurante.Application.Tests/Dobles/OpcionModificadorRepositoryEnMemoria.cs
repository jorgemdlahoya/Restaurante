using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Tests.Dobles;

/// <summary>
/// Repositorio en memoria que emula el filtro global de EF: sólo ve las opciones del restaurante del contexto y no
/// eliminadas. <see cref="Opciones"/> expone el almacén completo.
/// </summary>
public sealed class OpcionModificadorRepositoryEnMemoria(IContextoRestaurante? contexto = null) : IOpcionModificadorRepository
{
    private readonly Guid? _restauranteId = contexto?.RestauranteId;

    public List<OpcionModificador> Opciones { get; } = new();

    public int GuardadosLlamados { get; private set; }

    private IEnumerable<OpcionModificador> Visibles =>
        Opciones.Where(o => o.RestauranteId == _restauranteId && o.EliminadaEn is null);

    public Task<OpcionModificador?> ObtenerPorIdAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(Visibles.FirstOrDefault(o => o.Id == id));

    public Task<IReadOnlyList<OpcionModificador>> ListarPorGrupoAsync(Guid grupoId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<OpcionModificador>>(Visibles.Where(o => o.GrupoId == grupoId)
            .OrderBy(o => o.Orden).ThenBy(o => o.Nombre, StringComparer.Ordinal).ThenBy(o => o.Id).ToList());

    public Task<IReadOnlyList<OpcionModificador>> ListarActivasDeGruposAsync(IReadOnlyCollection<Guid> grupoIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<OpcionModificador>>(Visibles.Where(o => o.Activa && grupoIds.Contains(o.GrupoId))
            .OrderBy(o => o.GrupoId).ThenBy(o => o.Orden).ThenBy(o => o.NombreNormalizado, StringComparer.Ordinal)
            .ThenBy(o => o.Id).ToList());

    public Task<IReadOnlyList<OpcionModificador>> ListarParaModificarAsync(Guid grupoId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<OpcionModificador>>(Visibles.Where(o => o.GrupoId == grupoId).ToList());

    public Task<bool> ExisteNombreAsync(Guid grupoId, string nombreNormalizado, Guid? excluirId, CancellationToken ct) =>
        Task.FromResult(Visibles.Any(o =>
            o.GrupoId == grupoId && o.Id != excluirId && o.NombreNormalizado == nombreNormalizado));

    public void Agregar(OpcionModificador opcion) => Opciones.Add(opcion);

    public Task GuardarCambiosAsync(CancellationToken ct)
    {
        GuardadosLlamados++;
        return Task.CompletedTask;
    }
}
