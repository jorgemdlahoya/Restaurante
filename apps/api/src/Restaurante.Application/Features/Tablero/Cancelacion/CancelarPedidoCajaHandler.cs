using MediatR;
using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Tablero.Acciones;
using Restaurante.Application.Features.WhatsApp.Avisos;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Tablero.Cancelacion;

/// <summary>
/// Cancela el pedido desde Caja con el usuario actual, la hora del <see cref="TimeProvider"/> y el texto del motivo
/// (018/RF-04), con el guardado, reintento y aviso a los tableros de <see cref="AccionTablero"/> (RF-08, RF-09). Sólo
/// si el pedido cambió avisa al cliente por WhatsApp desde el número de la sucursal (RF-10); un envío fallido no
/// deshace la cancelación y responde <c>AvisoEnviado = false</c> (RF-11). El log lleva sólo el id del pedido (RNF-02).
/// </summary>
public sealed class CancelarPedidoCajaHandler(
    AccionTablero accion,
    IUsuarioActual usuario,
    TimeProvider tiempo,
    ISucursalRepository sucursales,
    IEnviadorWhatsApp enviador,
    IBajaAvisosRepository bajas,
    ILogger<CancelarPedidoCajaHandler> logger)
    : IRequestHandler<CancelarPedidoCajaCommand, CancelacionPedidoDto>
{
    public async Task<CancelacionPedidoDto> Handle(CancelarPedidoCajaCommand request, CancellationToken cancellationToken)
    {
        var texto = TextosMotivoCancelacion.Texto(request.Motivo!.Value, request.Detalle);
        var usuarioId = usuario.Id;
        var ahora = tiempo.GetUtcNow();

        var (pedido, cambio) = await accion.AplicarAsync(
            request.PedidoId, p => p.CancelarEnCaja(texto, usuarioId, ahora), cancellationToken);

        var avisoEnviado = cambio && await AvisarClienteAsync(pedido, texto);
        return new CancelacionPedidoDto(pedido.Id, pedido.Estado.ToString(), pedido.Pagado, avisoEnviado);
    }

    /// <summary>
    /// Sin el token de la petición: la cancelación ya está guardada y el cliente debe enterarse aunque Caja se
    /// desconecte. Cualquier excepción cuenta como envío fallido; no se adjunta al log porque su mensaje podría
    /// incluir el teléfono o el texto (Art. 1.5).
    /// </summary>
    private async Task<bool> AvisarClienteAsync(Pedido pedido, string motivo)
    {
        try
        {
            var sucursal = await sucursales.ObtenerPorIdAsync(pedido.SucursalId, CancellationToken.None);
            // 023/RF-22: con baja de avisos de esa sucursal no se envía y responde AvisoEnviado = false.
            if (sucursal is not null
                && !await bajas.EstaDadoDeBajaAsync(sucursal.Id, pedido.TelefonoCliente, CancellationToken.None)
                && await enviador.EnviarAsync(
                    OrigenWhatsApp.De(sucursal), pedido.TelefonoCliente,
                    new AvisoWhatsApp.PedidoCancelado(pedido.Numero, motivo), CancellationToken.None))
            {
                return true;
            }
        }
        catch (Exception)
        {
            // Se registra abajo, igual que un rechazo del enviador.
        }

        logger.LogWarning("No se pudo avisar por WhatsApp la cancelación del pedido {PedidoId}", pedido.Id);
        return false;
    }
}
