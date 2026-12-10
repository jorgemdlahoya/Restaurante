namespace Restaurante.WebApi.Seguridad;

/// <summary>
/// Restaurante y sucursal que <see cref="MiddlewareContextoSucursal"/> fijó y validó para la petición, guardados en
/// <c>HttpContext.Items[<see cref="Clave"/>]</c>. Existe para <c>TableroHub</c>: SignalR conserva los <c>Items</c> de la
/// petición que abre la conexión, pero no su ámbito de DI (con LongPolling el hub recibe un ámbito nuevo en el que
/// <see cref="ContextoRestaurante"/> y <see cref="ContextoSucursal"/> están vacíos).
/// </summary>
public sealed record SucursalFijada(Guid RestauranteId, Guid SucursalId)
{
    public static readonly object Clave = typeof(SucursalFijada);
}
