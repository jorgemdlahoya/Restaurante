using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Tablero.ObtenerTableroCaja;

public sealed class ObtenerTableroCajaHandler(IPedidoRepository pedidos)
    : IRequestHandler<ObtenerTableroCajaQuery, TableroCajaDto>
{
    private static readonly EstadoPedido[] Estados =
        [EstadoPedido.Confirmada, EstadoPedido.EnPreparacion, EstadoPedido.ListaParaEntrega];

    public async Task<TableroCajaDto> Handle(ObtenerTableroCajaQuery request, CancellationToken cancellationToken)
    {
        var activos = await pedidos.ListarActivosAsync(Estados, cancellationToken);
        var zona = await pedidos.ObtenerZonaHorariaSucursalAsync(cancellationToken);
        return new TableroCajaDto(zona, [.. activos.Select(Mapear)]);
    }

    private static PedidoCajaDto Mapear(Pedido p) => new(
        p.Id, p.Numero, p.Canal.ToString(), p.Estado.ToString(), p.CreadoEn, p.NombreCliente, p.TelefonoCliente,
        p.Total, p.Pagado, p.PagadoEn,
        p.AvisoListaFallido);
}
