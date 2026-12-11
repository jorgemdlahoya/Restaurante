using MediatR;
using Restaurante.Application.Abstracciones;

namespace Restaurante.Application.Features.Impresoras;

public sealed record ListarImpresorasQuery : IRequest<IReadOnlyList<ImpresoraDto>>;

/// <summary>Impresoras activas de la sucursal, por nombre sin distinguir mayúsculas (021/RF-01).</summary>
public sealed class ListarImpresorasHandler(IDispositivoImpresionRepository impresoras)
    : IRequestHandler<ListarImpresorasQuery, IReadOnlyList<ImpresoraDto>>
{
    public async Task<IReadOnlyList<ImpresoraDto>> Handle(ListarImpresorasQuery request, CancellationToken ct)
    {
        var lista = await impresoras.ListarAsync(ct);
        return lista
            .OrderBy(d => d.Nombre, StringComparer.OrdinalIgnoreCase)
            .ThenBy(d => d.Id)
            .Select(ImpresoraDto.Desde)
            .ToList();
    }
}
