using Microsoft.AspNetCore.SignalR;
using Restaurante.Application.Abstracciones;

namespace Restaurante.WebApi.TiempoReal;

/// <summary>
/// Envía <see cref="TableroHub.EventoPedidoCambio"/> con <c>{ pedidoId, tipo }</c> (<c>"nuevo"</c> / <c>"actualizado"</c>)
/// al grupo de la sucursal (017/RF-18, RNF-03). Nunca lanza: si el envío falla registra el fallo con el id del pedido
/// (sin datos del cliente) y vuelve, para que la operación ya guardada responda igual (RF-20).
/// </summary>
public sealed partial class NotificadorTableroSignalR(
    IHubContext<TableroHub> hub, ILogger<NotificadorTableroSignalR> log) : INotificadorTablero
{
    public async Task PedidoCambioAsync(
        Guid restauranteId, Guid sucursalId, Guid pedidoId, TipoCambioTablero tipo, CancellationToken ct)
    {
        try
        {
            var aviso = new AvisoPedidoCambio(pedidoId, tipo == TipoCambioTablero.Nuevo ? "nuevo" : "actualizado");
            await hub.Clients.Group(TableroHub.Grupo(restauranteId, sucursalId))
                .SendAsync(TableroHub.EventoPedidoCambio, aviso, ct);
        }
        catch (Exception ex)
        {
            AvisoFallido(log, ex, pedidoId);
        }
    }

    /// <summary>Contenido del aviso: sólo el id y el tipo (RNF-03).</summary>
    private sealed record AvisoPedidoCambio(Guid PedidoId, string Tipo);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo avisar al tablero del cambio del pedido {PedidoId}")]
    private static partial void AvisoFallido(ILogger logger, Exception ex, Guid pedidoId);
}
