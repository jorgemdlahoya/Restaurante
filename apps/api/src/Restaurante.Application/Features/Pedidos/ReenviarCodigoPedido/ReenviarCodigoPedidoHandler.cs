using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Pedidos.Verificacion;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Pedidos.ReenviarCodigoPedido;

/// <summary>
/// Genera y envía otro código para el pedido web. Orden: pedido del contexto (404) → pendiente y vigente (409, como la
/// confirmación; un pedido vencido se expira) → límite de envíos por teléfono (429) → sin verificación (pedidos de la
/// 015) la crea sin descontar un reenvío; con verificación la renueva, lo que invalida el código anterior y reinicia
/// los intentos (409 si no quedan reenvíos) → guardar → enviar y anotar el envío (016/RF-09..RF-11, RF-13, RF-14).
/// Ante un conflicto de concurrencia recarga y repite hasta <see cref="PedidoPorConfirmar.MaxRecargas"/> veces;
/// después, 409 «Inténtalo de nuevo» sin haber enviado nada (016/RNF-02).
/// </summary>
/// <exception cref="NoEncontradoException">El pedido no existe en el restaurante y la sucursal del contexto.</exception>
/// <exception cref="ConflictoException">El pedido no admite códigos nuevos, o la concurrencia no cede.</exception>
/// <exception cref="DemasiadasSolicitudesException">El teléfono ya recibió el máximo de códigos en la última hora.</exception>
/// <exception cref="ReenviosAgotadosException">El pedido ya usó sus reenvíos.</exception>
public sealed class ReenviarCodigoPedidoHandler(
    IPedidoRepository pedidos,
    IVerificacionPedidoRepository verificaciones,
    ServicioCodigoPedido servicioCodigo,
    IReloj reloj,
    OpcionesVerificacion opciones)
    : IRequestHandler<ReenviarCodigoPedidoCommand, CodigoReenviadoDto>
{
    public async Task<CodigoReenviadoDto> Handle(ReenviarCodigoPedidoCommand request, CancellationToken cancellationToken)
    {
        var (pedido, verificacion, codigo) = await PedidoPorConfirmar.ConRecargasAsync(
            verificaciones, () => RenovarAsync(request.PedidoId, cancellationToken));

        // Tras guardar, el código anterior ya no vale: el envío y su anotación no dependen de la petición, para que un
        // corte del cliente no deje el envío sin registrar (ni un reenvío fallido descontado en el siguiente).
        var enviado = await servicioCodigo.EnviarAsync(pedido, codigo, verificacion, CancellationToken.None);
        return new CodigoReenviadoDto(
            verificacion.ReenviosDisponibles, verificacion.VenceEn, enviado, opciones.ModoPruebas ? codigo : null);
    }

    private async Task<(Pedido Pedido, VerificacionPedido Verificacion, string Codigo)> RenovarAsync(
        Guid pedidoId, CancellationToken ct)
    {
        var ahora = reloj.Ahora;
        var pedido = await PedidoPorConfirmar.ObtenerAsync(pedidos, pedidoId, ct);
        await PedidoPorConfirmar.ExigirPendienteAsync(pedido, ahora, verificaciones, ct);
        // Antes de tocar la verificación: un 429 no escribe nada (016/RF-11).
        await servicioCodigo.ComprobarLimiteAsync(pedido.TelefonoCliente, ahora, ct);

        var codigo = CodigoVerificacion.Generar();
        var verificacion = await verificaciones.ObtenerPorPedidoAsync(pedido.Id, ct);
        if (verificacion is null)
        {
            // Pedido registrado con la 015: su primer código no descuenta un reenvío.
            verificacion = VerificacionPedido.Crear(
                pedido.RestauranteId, pedido.SucursalId, pedido.Id, codigo, ahora, pedido.LimiteConfirmacion);
            verificaciones.Agregar(verificacion);
        }
        else
        {
            verificacion.Renovar(codigo, ahora, pedido.LimiteConfirmacion);
        }

        await verificaciones.GuardarCambiosAsync(ct);
        return (pedido, verificacion, codigo);
    }
}
