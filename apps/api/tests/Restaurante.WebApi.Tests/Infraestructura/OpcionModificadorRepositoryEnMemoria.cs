using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Menu;

namespace Restaurante.WebApi.Tests.Infraestructura;

/// <summary>Almacén de opciones de modificadores, compartido por todas las peticiones de una <see cref="FabricaApi"/>, sin filtrar.</summary>
public sealed class AlmacenOpciones
{
    public List<OpcionModificador> Opciones { get; } = new();
}

/// <summary>
/// Repositorio por petición que emula el filtro global de EF: sólo ve las opciones del
/// <see cref="IContextoRestaurante"/> de la petición y no eliminadas.
/// </summary>
public sealed class OpcionModificadorRepositoryEnMemoria(AlmacenOpciones almacen, IContextoRestaurante contexto)
    : IOpcionModificadorRepository
{
    private IEnumerable<OpcionModificador> Visibles =>
        almacen.Opciones.Where(o => o.RestauranteId == contexto.RestauranteId && o.EliminadaEn is null);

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

    public void Agregar(OpcionModificador opcion) => almacen.Opciones.Add(opcion);

    public Task GuardarCambiosAsync(CancellationToken ct) => Task.CompletedTask;
}
