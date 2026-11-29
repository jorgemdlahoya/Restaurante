using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Sucursales.EstadoAtencion;
using Restaurante.WebApi.Seguridad;

namespace Restaurante.WebApi.Directorio;

/// <summary>
/// Evalúa el estado de atención de una sucursal en un ámbito hijo: fija ahí restaurante y sucursal y envía
/// <see cref="ObtenerDetalleEstadoQuery"/>, de modo que el filtro de aislamiento y el horario son los de esa sucursal
/// y nunca los de la petición (constitución Art. 8.3 y 12.3).
/// </summary>
public sealed class EstadoAtencionPorSucursal(IServiceScopeFactory ambitos) : IEstadoAtencionPorSucursal
{
    public async Task<EstadoAtencionDetalle> CalcularAsync(Guid restauranteId, Guid sucursalId, CancellationToken ct)
    {
        await using var ambito = ambitos.CreateAsyncScope();
        ambito.ServiceProvider.GetRequiredService<ContextoRestaurante>().Establecer(restauranteId);
        ambito.ServiceProvider.GetRequiredService<ContextoSucursal>().Establecer(sucursalId);
        return await ambito.ServiceProvider.GetRequiredService<IMediator>().Send(new ObtenerDetalleEstadoQuery(), ct);
    }
}
