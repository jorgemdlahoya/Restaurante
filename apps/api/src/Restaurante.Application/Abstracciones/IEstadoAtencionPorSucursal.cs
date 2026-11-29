using Restaurante.Application.Features.Sucursales.EstadoAtencion;

namespace Restaurante.Application.Abstracciones;

/// <summary>
/// Calcula el estado de atención de una sucursal concreta con su propio horario y cierres (008/RF-02), sin
/// depender del contexto de la petición: cada llamada evalúa en un ámbito aislado.
/// </summary>
public interface IEstadoAtencionPorSucursal
{
    Task<EstadoAtencionDetalle> CalcularAsync(Guid restauranteId, Guid sucursalId, CancellationToken ct);
}
