using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Pedidos.Verificacion;
using Restaurante.Domain.Pedidos;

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
    private const int DigitosTerminacion = 4;

    public async Task<PedidoPublicoDto> Handle(ObtenerPedidoPublicoQuery request, CancellationToken cancellationToken)
    {
        var pedido = await PedidoPorConfirmar.ObtenerAsync(pedidos, request.PedidoId, cancellationToken);
        var estado = pedido.EstadoEfectivo(reloj.Ahora);

        VerificacionPublicaDto? publica = null;
        if (estado == EstadoPedido.PendienteConfirmacion
            && await verificaciones.ObtenerPorPedidoAsync(pedido.Id, cancellationToken) is { } v)
        {
            publica = new VerificacionPublicaDto(v.VenceEn, v.IntentosRestantes, v.ReenviosDisponibles, v.UltimoEnvioFallido);
        }

        var telefono = pedido.TelefonoCliente;
        var terminacion = telefono.Length <= DigitosTerminacion ? telefono : telefono[^DigitosTerminacion..];
        return new PedidoPublicoDto(pedido.Numero, estado.ToString(), pedido.Total, terminacion, publica);
    }
}
