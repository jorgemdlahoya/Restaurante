using MediatR;
using Restaurante.Application.Abstracciones;

namespace Restaurante.Application.Features.Sucursales.EstadoAtencion;

/// <summary>Estado de atención desglosado de la sucursal del contexto; lo usa el directorio público (008/RF-02).</summary>
public sealed record ObtenerDetalleEstadoQuery : IRequest<EstadoAtencionDetalle>;

/// <summary>Mismo cálculo que <see cref="ObtenerEstadoAtencionHandler"/>, devolviendo el detalle sin texto.</summary>
public sealed class ObtenerDetalleEstadoHandler(
    ISucursalRepository sucursales, ICierreTemporalRepository cierres, IContextoSucursal contexto, IReloj reloj)
    : IRequestHandler<ObtenerDetalleEstadoQuery, EstadoAtencionDetalle>
{
    public async Task<EstadoAtencionDetalle> Handle(ObtenerDetalleEstadoQuery request, CancellationToken cancellationToken)
    {
        var i = await CargadorEstadoAtencion.CargarAsync(sucursales, cierres, contexto, reloj, cancellationToken);
        return CalculadoraEstadoAtencion.CalcularDetalle(i.Ahora, i.Zona, i.Horario, i.Cierres);
    }
}
