using MediatR;
using Restaurante.Application.Abstracciones;

namespace Restaurante.Application.Features.Sucursales.EstadoAtencion;

/// <summary>Calcula el estado de atención con el reloj, el horario y los cierres vigentes; una sucursal inactiva no está disponible.</summary>
public sealed class ObtenerEstadoAtencionHandler(
    ISucursalRepository sucursales, ICierreTemporalRepository cierres, IContextoSucursal contexto, IReloj reloj)
    : IRequestHandler<ObtenerEstadoAtencionQuery, EstadoAtencionDto>
{
    public async Task<EstadoAtencionDto> Handle(ObtenerEstadoAtencionQuery request, CancellationToken cancellationToken)
    {
        var i = await CargadorEstadoAtencion.CargarAsync(sucursales, cierres, contexto, reloj, cancellationToken);
        return CalculadoraEstadoAtencion.Calcular(i.Ahora, i.Zona, i.Horario, i.Cierres);
    }
}
