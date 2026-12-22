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

    /// <summary>
    /// Todos los trabajos (originales y reimpresiones, en cualquier estado) de ese pedido y estación en la sucursal
    /// del contexto; con seguimiento (030/RF-09, RF-10). La estación es una sola: Mostrador o Cocina.
    /// </summary>
    Task<IReadOnlyList<TrabajoImpresion>> ListarPorPedidoAsync(
        Guid pedidoId, EstacionImpresion estacion, CancellationToken ct);

    void Agregar(TrabajoImpresion trabajo);

    /// <summary>
    /// Guarda; lanza <c>ConflictoConcurrenciaException</c> si otro contexto cambió el trabajo antes y
    /// <c>TrabajoEsperandoException</c> si el pedido ya tiene un trabajo sin terminar en esa estación (030/RF-09).
    /// </summary>
    Task GuardarCambiosAsync(CancellationToken ct);
}
