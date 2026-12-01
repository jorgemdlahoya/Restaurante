using Restaurante.Domain.Menu;

namespace Restaurante.Application.Abstracciones;

/// <summary>Opciones de modificadores en el restaurante del contexto, sin eliminadas (filtros globales).</summary>
public interface IOpcionModificadorRepository
{
    /// <summary>Con seguimiento.</summary>
    Task<OpcionModificador?> ObtenerPorIdAsync(Guid id, CancellationToken ct);

    /// <summary>Por orden, nombre e id; sin seguimiento.</summary>
    Task<IReadOnlyList<OpcionModificador>> ListarPorGrupoAsync(Guid grupoId, CancellationToken ct);

    /// <summary>
    /// Sólo las activas de los grupos dados, por grupo, orden, nombre e id; sin seguimiento. Con la lista vacía no
    /// consulta.
    /// </summary>
    Task<IReadOnlyList<OpcionModificador>> ListarActivasDeGruposAsync(IReadOnlyCollection<Guid> grupoIds, CancellationToken ct);

    /// <summary>Con seguimiento, para modificarlas en el mismo guardado.</summary>
    Task<IReadOnlyList<OpcionModificador>> ListarParaModificarAsync(Guid grupoId, CancellationToken ct);

    Task<bool> ExisteNombreAsync(Guid grupoId, string nombreNormalizado, Guid? excluirId, CancellationToken ct);

    void Agregar(OpcionModificador opcion);

    /// <summary>
    /// Guarda; el índice único del nombre se traduce a <c>ConflictoCamposException</c> (<c>nombre</c>,
    /// <see cref="Features.OpcionesModificador.MensajesOpcion.NombreRepetido"/>).
    /// </summary>
    Task GuardarCambiosAsync(CancellationToken ct);
}
