using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Restaurante.WebApi.Seguridad;

namespace Restaurante.WebApi.TiempoReal;

/// <summary>
/// Hub de avisos de los teléfonos de impresión, publicado en <see cref="Ruta"/> (021/RF-19). No expone métodos al
/// cliente: sólo une la conexión al grupo de su sucursal, al que <see cref="NotificadorImpresionSignalR"/> envía
/// <see cref="Evento"/> con <c>{ pedidoId }</c>.
/// </summary>
/// <remarks>
/// <para>Se autentica con el esquema <c>Dispositivo</c> (cabecera <c>X-Codigo-Dispositivo</c>): sin código o con un
/// código no válido de la sucursal, la negociación responde 401 "Dispositivo no autorizado". Los middlewares de
/// contexto ya validaron restaurante y sucursal (404 si no).</para>
/// <para>Como en <see cref="TableroHub"/>, la sucursal se lee de <see cref="SucursalFijada"/> en los <c>Items</c> de
/// <c>Context.GetHttpContext()</c>, no de <c>ContextoSucursal</c> (otro ámbito de DI). Como defensa, sin sucursal
/// fijada o sin dispositivo autenticado la conexión se aborta.</para>
/// <para>Limitación conocida: la autenticación ocurre sólo al negociar y conectar. Un teléfono dado de baja o con el
/// código regenerado que ya esté conectado sigue en el grupo y recibe <see cref="Evento"/> (sólo un id de pedido, sin
/// acceso a la cola por HTTP) hasta que se desconecte. Cerrar esas conexiones queda diferido (PRN-03).</para>
/// </remarks>
[Authorize(AuthenticationSchemes = AutenticacionDispositivo.Esquema)]
public sealed class ImpresionHub : Hub
{
    public const string Ruta = "/api/r/{slug}/s/{sucursal}/impresion/tiempo-real";
    public const string Evento = "NuevoPedidoGuardado";

    /// <summary>Nombre del grupo de una sucursal: <c>"impresion:{restauranteId}:{sucursalId}"</c>.</summary>
    public static string Grupo(Guid restauranteId, Guid sucursalId) => $"impresion:{restauranteId}:{sucursalId}";

    public override async Task OnConnectedAsync()
    {
        var fijada = Context.GetHttpContext()?.Items[SucursalFijada.Clave] as SucursalFijada;
        var dispositivo = Context.User?.FindFirst(AutenticacionDispositivo.ClaimDispositivo)?.Value;

        if (fijada is null || dispositivo is null)
        {
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(
            Context.ConnectionId, Grupo(fijada.RestauranteId, fijada.SucursalId), Context.ConnectionAborted);
        await base.OnConnectedAsync();
    }
}
