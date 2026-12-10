using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Pedidos.Verificacion;

namespace Restaurante.Application.Features.Pedidos.ObtenerPedidoPublico;

/// <summary>
/// Consulta de sólo lectura: el estado es el efectivo a la hora actual (un pendiente vencido se ve Expirada) y no se
/// escribe nada. Un pedido de otra sucursal u otro restaurante responde 404 (016/RF-14, RF-15).
/// </summary>
/// <exception cref="Restaurante.Application.Comun.Excepciones.NoEncontradoException">El pedido no existe en el contexto.</exception>
public sealed class ObtenerPedidoPublicoHandler(
    IPedidoRepository pedidos, IVerificacionPedidoRepository verificaciones, IReloj reloj)
    : IRequestHandler<ObtenerPedidoPublicoQuery, PedidoPublicoDto>
{
    public async Task<PedidoPublicoDto> Handle(ObtenerPedidoPublicoQuery request, CancellationToken cancellationToken)
    {
        var pedido = await PedidoPorConfirmar.ObtenerAsync(pedidos, request.PedidoId, cancellationToken);
        return await PedidoPublicoMapeo.AsDtoAsync(pedido, reloj.Ahora, verificaciones, cancellationToken);
    }
}
