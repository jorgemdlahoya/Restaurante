using Restaurante.Domain.Menu;

namespace Restaurante.Application.Abstracciones;

/// <summary>
/// Un grupo con el número de platillos distintos (no eliminados) que lo usan, por platillo o por variante, y con sus
/// opciones activas (no eliminadas).
/// </summary>
public sealed record GrupoConUso(GrupoModificadores Grupo, int PlatillosQueLoUsan, int OpcionesActivas);

/// <summary>Un grupo vinculado a una variante concreta.</summary>
public sealed record GrupoDeVariante(Guid VarianteId, GrupoConUso Grupo);

/// <summary>
/// Un vínculo de un grupo activo (no eliminado) con un platillo (<see cref="PlatilloId"/>) o con una variante
/// (<see cref="VarianteId"/>), uno solo de los dos, con las opciones activas del grupo.
/// </summary>
public sealed record VinculoDeGrupoActivo(Guid? PlatilloId, Guid? VarianteId, GrupoModificadores Grupo, int OpcionesActivas);

/// <summary>Grupos de modificadores y sus vínculos en el restaurante del contexto, sin grupos eliminados (filtro global).</summary>
public interface IGrupoModificadoresRepository
{
    /// <summary>Con seguimiento.</summary>
    Task<GrupoModificadores?> ObtenerPorIdAsync(Guid id, CancellationToken ct);

    /// <summary>Catálogo ordenado por nombre e id, con el uso calculado en una sola consulta.</summary>
    Task<IReadOnlyList<GrupoConUso>> ListarConUsoAsync(CancellationToken ct);

    Task<int> ContarPlatillosQueLoUsanAsync(Guid grupoId, CancellationToken ct);

    /// <summary>Opciones activas y no eliminadas del grupo (011/RF-13), para las respuestas de un solo grupo.</summary>
    Task<int> ContarOpcionesActivasAsync(Guid grupoId, CancellationToken ct);

    Task<bool> ExisteNombreAsync(string nombreNormalizado, Guid? excluirId, CancellationToken ct);

    /// <summary>Si el grupo tiene algún vínculo con un platillo o con una variante.</summary>
    Task<bool> TieneVinculosAsync(Guid grupoId, CancellationToken ct);

    /// <summary>Grupos vinculados a todo el platillo, por fecha de vínculo y grupo.</summary>
    Task<IReadOnlyList<GrupoConUso>> ListarDePlatilloAsync(Guid platilloId, CancellationToken ct);

    /// <summary>Grupos vinculados a las variantes dadas, por fecha de vínculo y grupo.</summary>
    Task<IReadOnlyList<GrupoDeVariante>> ListarDeVariantesAsync(
        IReadOnlyCollection<Guid> varianteIds, CancellationToken ct);

    /// <summary>
    /// Sin seguimiento: vínculos de platillo y de variante de los grupos activos y no eliminados, con las opciones
    /// activas contadas en la misma consulta (dos consultas en total).
    /// </summary>
    Task<IReadOnlyList<VinculoDeGrupoActivo>> ListarVinculosDeGruposActivosAsync(CancellationToken ct);

    /// <summary>Con seguimiento.</summary>
    Task<GrupoPlatillo?> ObtenerVinculoPlatilloAsync(Guid grupoId, Guid platilloId, CancellationToken ct);

    /// <summary>Con seguimiento.</summary>
    Task<GrupoVariante?> ObtenerVinculoVarianteAsync(Guid grupoId, Guid varianteId, CancellationToken ct);

    /// <summary>Con seguimiento, para quitarlos en el mismo guardado.</summary>
    Task<IReadOnlyList<GrupoPlatillo>> ListarVinculosDePlatilloParaModificarAsync(Guid platilloId, CancellationToken ct);

    /// <summary>Con seguimiento, para quitarlos en el mismo guardado.</summary>
    Task<IReadOnlyList<GrupoVariante>> ListarVinculosDeVariantesParaModificarAsync(
        IReadOnlyCollection<Guid> varianteIds, CancellationToken ct);

    void Agregar(GrupoModificadores grupo);

    void AgregarVinculo(GrupoPlatillo vinculo);

    void AgregarVinculo(GrupoVariante vinculo);

    void QuitarVinculo(GrupoPlatillo vinculo);

    void QuitarVinculo(GrupoVariante vinculo);

    /// <summary>
    /// Guarda; el índice único del nombre se traduce a <c>ConflictoCamposException</c> (<c>nombre</c>) y la clave
    /// primaria de un vínculo a <c>ConflictoException</c> (<see cref="Features.GruposModificadores.MensajesGrupo.YaVinculado"/>).
    /// </summary>
    Task GuardarCambiosAsync(CancellationToken ct);
}
