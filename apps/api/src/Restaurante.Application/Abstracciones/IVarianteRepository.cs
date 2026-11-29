using Restaurante.Domain.Menu;

namespace Restaurante.Application.Abstracciones;

/// <summary>Variantes del restaurante del contexto, sin eliminadas (filtro global).</summary>
public interface IVarianteRepository
{
    Task<Variante?> ObtenerPorIdAsync(Guid id, CancellationToken ct);

    /// <summary>Variantes del platillo ordenadas por precio, nombre e id.</summary>
    Task<IReadOnlyList<Variante>> ListarPorPlatilloAsync(Guid platilloId, CancellationToken ct);

    /// <summary>
    /// Las mismas variantes que <see cref="ListarPorPlatilloAsync"/> pero con seguimiento, para modificarlas y
    /// guardarlas con el mismo contexto (p. ej. la eliminación en cascada del platillo).
    /// </summary>
    Task<IReadOnlyList<Variante>> ListarParaModificarAsync(Guid platilloId, CancellationToken ct);

    Task<bool> ExisteNombreAsync(Guid platilloId, string nombreNormalizado, Guid? excluirId, CancellationToken ct);

    Task<bool> ExisteSkuAsync(string skuNormalizado, Guid? excluirId, CancellationToken ct);

    /// <summary>Variantes no eliminadas del platillo, activas e inactivas.</summary>
    Task<int> ContarPorPlatilloAsync(Guid platilloId, CancellationToken ct);

    void Agregar(Variante variante);

    /// <summary>Guarda; una violación de unicidad se traduce a <c>ConflictoCamposException</c>.</summary>
    Task GuardarCambiosAsync(CancellationToken ct);
}
