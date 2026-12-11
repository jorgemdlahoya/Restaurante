using Restaurante.Domain.Impresion;

namespace Restaurante.Application.Abstracciones;

public interface ITrabajoImpresionRepository
{
    /// <summary>
    /// Trabajos de la sucursal del contexto en esas estaciones y en estado distinto de <c>Impreso</c>, por fecha de
    /// creación y luego por id; sin seguimiento. La vigencia del reclamo se filtra después con
    /// <see cref="TrabajoImpresion.EstaDisponible"/>.
    /// </summary>
    Task<IReadOnlyList<TrabajoImpresion>> ListarPorEstacionesAsync(EstacionImpresion estaciones, CancellationToken ct);

    /// <summary>Trabajo de la sucursal del contexto; con seguimiento.</summary>
    Task<TrabajoImpresion?> ObtenerPorIdAsync(Guid id, CancellationToken ct);

    void Agregar(TrabajoImpresion trabajo);

    /// <summary>Guarda; lanza <c>ConflictoConcurrenciaException</c> si otro contexto cambió el trabajo antes.</summary>
    Task GuardarCambiosAsync(CancellationToken ct);
}
