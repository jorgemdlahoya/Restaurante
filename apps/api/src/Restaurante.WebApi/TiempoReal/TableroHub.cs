using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Restaurante.Application.Comun;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Seguridad;

namespace Restaurante.WebApi.TiempoReal;

/// <summary>
/// Hub de avisos de los tableros de Cocina y Caja, publicado en <see cref="Ruta"/> (017/RF-18, RF-19). No expone
/// métodos al cliente: sólo une la conexión al grupo de su sucursal, al que <see cref="NotificadorTableroSignalR"/>
/// envía <see cref="EventoPedidoCambio"/> con <c>{ pedidoId, tipo }</c> (RNF-03).
/// </summary>
/// <remarks>
/// <para>Los middlewares de contexto ya validaron restaurante, sucursal y acceso del usuario en la negociación y en
/// cada petición de la conexión (404 si no, 004/RF-15) y <c>[Authorize]</c> exige token (401) con un rol de los
/// tableros (403).</para>
/// <para>La sucursal se lee de <see cref="SucursalFijada"/> en los <c>Items</c> de <c>Context.GetHttpContext()</c>, no
/// de <see cref="ContextoSucursal"/>: SignalR crea otro ámbito de DI para el hub (con LongPolling, también para el
/// <c>HttpContext</c> de la conexión), donde los servicios <i>scoped</i> que fijaron los middlewares llegan vacíos; los
/// <c>Items</c> sí se conservan. Como defensa, sin sucursal fijada o con un rol ajeno la conexión se aborta.</para>
/// </remarks>
[Authorize(Roles = RolesTablero)]
public sealed class TableroHub : Hub
{
    public const string Ruta = "/api/r/{slug}/s/{sucursal}/tablero/tiempo-real";
    public const string EventoPedidoCambio = "PedidoCambio";

    /// <summary>Roles de RF-02 ∪ RF-11, con el mismo texto del claim <c>role</c> que comprueba <c>[RequiereRol]</c>.</summary>
    private const string RolesTablero = "administrador_general,administrador_sucursal,cocinero,cajero";

    private static readonly HashSet<string> RolesAdmitidos =
    [
        Rol.AdministradorGeneral.ComoTexto(),
        Rol.AdministradorSucursal.ComoTexto(),
        Rol.Cocinero.ComoTexto(),
        Rol.Cajero.ComoTexto(),
    ];

    /// <summary>Nombre del grupo de una sucursal: <c>"{restauranteId}:{sucursalId}"</c>.</summary>
    public static string Grupo(Guid restauranteId, Guid sucursalId) => $"{restauranteId}:{sucursalId}";

    public override async Task OnConnectedAsync()
    {
        var fijada = Context.GetHttpContext()?.Items[SucursalFijada.Clave] as SucursalFijada;
        var rol = Context.User?.FindFirst("role")?.Value;

        if (fijada is null || rol is null || !RolesAdmitidos.Contains(rol))
        {
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(
            Context.ConnectionId, Grupo(fijada.RestauranteId, fijada.SucursalId), Context.ConnectionAborted);
        await base.OnConnectedAsync();
    }
}
