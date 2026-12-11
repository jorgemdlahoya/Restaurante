using Microsoft.AspNetCore.SignalR;
using Restaurante.Application.Abstracciones;

namespace Restaurante.WebApi.TiempoReal;

/// <summary>
/// Envía <see cref="ImpresionHub.Evento"/> con <c>{ pedidoId }</c> al grupo de teléfonos de impresión de la sucursal
/// (021/RF-19). Nunca lanza: si el envío falla registra el fallo con el id del pedido (sin datos del cliente) y vuelve,
/// para que la confirmación ya guardada responda igual (021/RF-20).
/// </summary>
public sealed partial class NotificadorImpresionSignalR(
    IHubContext<ImpresionHub> hub, ILogger<NotificadorImpresionSignalR> log) : INotificadorImpresion
{
    public async Task NuevoPedidoGuardadoAsync(Guid restauranteId, Guid sucursalId, Guid pedidoId, CancellationToken ct)
    {
        try
        {
            await hub.Clients.Group(ImpresionHub.Grupo(restauranteId, sucursalId))
                .SendAsync(ImpresionHub.Evento, new AvisoPedidoGuardado(pedidoId), ct);
        }
        catch (Exception ex)
        {
            AvisoFallido(log, ex, pedidoId);
        }
    }

    /// <summary>Contenido del aviso: sólo el id del pedido.</summary>
    private sealed record AvisoPedidoGuardado(Guid PedidoId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo avisar a los teléfonos de impresión del pedido {PedidoId}")]
    private static partial void AvisoFallido(ILogger logger, Exception ex, Guid pedidoId);
}
