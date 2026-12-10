using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Pedidos.ObtenerPedidoPublico;
using Restaurante.Application.Features.Pedidos.Verificacion;

namespace Restaurante.Application.Features.Pedidos.CancelarPedidoCliente;

/// <summary>
/// El cliente cancela su pedido web. Orden: pedido del contexto (404) → pendiente y vigente (409 «Este pedido ya no se
/// puede cancelar»; un pendiente vencido se expira, se guarda y responde 409 «Tu pedido expiró. Vuelve a hacerlo») →
/// cancelar → guardar → responde el pedido como la consulta pública. No envía WhatsApp ni avisa al tablero: el pedido
/// pendiente aún no está en Caja ni en Cocina (018/RF-15, RF-16). Ante un conflicto de concurrencia (p. ej. la
/// expiración automática) recarga y repite hasta <see cref="PedidoPorConfirmar.MaxRecargas"/> veces; después, 409
/// «Inténtalo de nuevo».
/// </summary>
/// <exception cref="NoEncontradoException">El pedido no existe en el restaurante y la sucursal del contexto.</exception>
/// <exception cref="ConflictoException">El pedido no se puede cancelar, expiró o la concurrencia no cede.</exception>
public sealed class CancelarPedidoClienteHandler(
    IPedidoRepository pedidos, IVerificacionPedidoRepository verificaciones, IReloj reloj)
    : IRequestHandler<CancelarPedidoClienteCommand, PedidoPublicoDto>
{
    public Task<PedidoPublicoDto> Handle(CancelarPedidoClienteCommand request, CancellationToken cancellationToken) =>
        PedidoPorConfirmar.ConRecargasAsync(verificaciones, () => IntentarAsync(request.PedidoId, cancellationToken));

    private async Task<PedidoPublicoDto> IntentarAsync(Guid pedidoId, CancellationToken ct)
    {
        var ahora = reloj.Ahora;
        var pedido = await PedidoPorConfirmar.ObtenerAsync(pedidos, pedidoId, ct);
        await PedidoPorConfirmar.ExigirPendienteAsync(
            pedido, ahora, verificaciones, ct, MensajesVerificacion.NoSePuedeCancelar);

        pedido.CancelarPorCliente(ahora);
        await verificaciones.GuardarCambiosAsync(ct);
        return await PedidoPublicoMapeo.AsDtoAsync(pedido, ahora, verificaciones, ct);
    }
}
