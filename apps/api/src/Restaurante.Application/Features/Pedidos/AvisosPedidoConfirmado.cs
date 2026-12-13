using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Pedidos;

/// <summary>
/// Avisos posteriores a confirmar un pedido, ya guardado: <see cref="TipoCambioTablero.Nuevo"/> a los tableros de la
/// sucursal (017/RF-18) y, si se crearon trabajos de impresión, a los teléfonos de impresión (021/RF-19). Compartido por
/// la confirmación web y el cierre por WhatsApp (025/RF-09, RF-18).
/// </summary>
/// <remarks>
/// Sin el token de la petición: el pedido ya está confirmado y los destinatarios deben saberlo aunque el cliente se
/// haya ido. Un fallo de un aviso nunca se propaga ni impide el otro (017/RF-20, 021/RF-20): se registra como
/// advertencia con sólo el id del pedido, sin datos del cliente.
/// </remarks>
public sealed class AvisosPedidoConfirmado(
    INotificadorTablero notificador,
    INotificadorImpresion notificadorImpresion,
    ILogger<AvisosPedidoConfirmado> logger)
{
    public async Task AvisarAsync(Pedido pedido, bool hayTrabajos)
    {
        await AvisarTableroAsync(pedido);
        if (hayTrabajos)
        {
            await AvisarImpresionAsync(pedido);
        }
    }

    private async Task AvisarTableroAsync(Pedido pedido)
    {
        try
        {
            await notificador.PedidoCambioAsync(
                pedido.RestauranteId, pedido.SucursalId, pedido.Id, TipoCambioTablero.Nuevo, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo avisar al tablero del pedido confirmado {PedidoId}", pedido.Id);
        }
    }

    private async Task AvisarImpresionAsync(Pedido pedido)
    {
        try
        {
            await notificadorImpresion.NuevoPedidoGuardadoAsync(
                pedido.RestauranteId, pedido.SucursalId, pedido.Id, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo avisar a los teléfonos de impresión del pedido {PedidoId}", pedido.Id);
        }
    }
}
