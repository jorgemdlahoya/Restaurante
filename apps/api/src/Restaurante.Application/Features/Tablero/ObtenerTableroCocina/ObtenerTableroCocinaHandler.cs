using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Tablero.ObtenerTableroCocina;

public sealed class ObtenerTableroCocinaHandler(IPedidoRepository pedidos)
    : IRequestHandler<ObtenerTableroCocinaQuery, TableroCocinaDto>
{
    private static readonly EstadoPedido[] Estados = [EstadoPedido.Confirmada, EstadoPedido.EnPreparacion];

    public async Task<TableroCocinaDto> Handle(ObtenerTableroCocinaQuery request, CancellationToken cancellationToken)
    {
        var activos = await pedidos.ListarActivosAsync(Estados, cancellationToken);
        var zona = await pedidos.ObtenerZonaHorariaSucursalAsync(cancellationToken);
        return new TableroCocinaDto(zona, [.. activos.Select(Mapear)]);
    }

    private static PedidoCocinaDto Mapear(Pedido p) => new(
        p.Id, p.Numero, p.Canal.ToString(), p.Estado.ToString(), p.CreadoEn,
        [.. p.Lineas.Select(l => new LineaCocinaDto(
            l.Cantidad, l.NombrePlatillo, l.NombreVariante,
            [.. l.Opciones.Select(o => new OpcionCocinaDto(o.NombreGrupo, o.NombreOpcion))]))]);
}
