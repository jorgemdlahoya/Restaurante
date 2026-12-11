using MediatR;
using Restaurante.Application.Abstracciones;

namespace Restaurante.Application.Features.Impresion;

public sealed record ListarTrabajosDisponiblesQuery : IRequest<IReadOnlyList<TrabajoImpresionDto>>;

/// <summary>
/// Trabajos disponibles de las estaciones del dispositivo en su sucursal —<c>Pendiente</c>, <c>Fallido</c> o con el
/// reclamo vencido—, del más antiguo al más reciente (021/RF-14). El orden es estable: en un empate se conserva el del repositorio
/// (por id).
/// </summary>
public sealed class ListarTrabajosDisponiblesHandler(
    ITrabajoImpresionRepository trabajos, IDispositivoActual dispositivo, IReloj reloj)
    : IRequestHandler<ListarTrabajosDisponiblesQuery, IReadOnlyList<TrabajoImpresionDto>>
{
    public async Task<IReadOnlyList<TrabajoImpresionDto>> Handle(
        ListarTrabajosDisponiblesQuery request, CancellationToken ct)
    {
        var ahora = reloj.Ahora;
        var lista = await trabajos.ListarPorEstacionesAsync(dispositivo.Estaciones, ct);
        return lista
            .Where(t => t.EstaDisponible(ahora))
            .OrderBy(t => t.CreadoEn)
            .Select(TrabajoImpresionDto.Desde)
            .ToList();
    }
}
