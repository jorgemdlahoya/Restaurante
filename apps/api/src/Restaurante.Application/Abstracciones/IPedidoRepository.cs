using Restaurante.Application.Features.Impresion.Tickets;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Abstracciones;

public interface IPedidoRepository
{
    /// <summary>Pedido de la sucursal con esa clave de idempotencia, con sus líneas y opciones; sin seguimiento.</summary>
    Task<Pedido?> ObtenerPorClaveAsync(Guid sucursalId, Guid clave, CancellationToken ct);

    /// <summary>Siguiente número del día en la sucursal (empieza en 1); llamar dentro de <see cref="EnTransaccionAsync{T}"/>.</summary>
    Task<int> SiguienteNumeroAsync(Guid sucursalId, DateOnly fechaLocal, CancellationToken ct);

    /// <summary>Pedido del restaurante y la sucursal del contexto; con seguimiento.</summary>
    Task<Pedido?> ObtenerPorIdAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// Pasa a <c>Expirada</c> los pedidos web en <c>PendienteConfirmacion</c> creados antes de <paramref name="limite"/>,
    /// de todos los restaurantes (016/RF-12); devuelve cuántos expiró.
    /// </summary>
    Task<int> ExpirarPendientesAsync(DateTimeOffset limite, CancellationToken ct);

    /// <summary>
    /// Pedidos de la sucursal del contexto en alguno de los estados, con líneas y opciones (por <c>Orden</c>), sin
    /// seguimiento y por <c>CreadoEn</c> ascendente. No se acota por día: un pedido activo de ayer sigue en el tablero (017/RF-01).
    /// </summary>
    Task<IReadOnlyList<Pedido>> ListarActivosAsync(IReadOnlyCollection<EstadoPedido> estados, CancellationToken ct);

    /// <summary>
    /// Nombre del pedido más reciente (<c>CreadoEn</c> descendente) del teléfono en el restaurante, de cualquier
    /// sucursal y canal, en <c>Confirmada</c>, <c>EnPreparacion</c>, <c>ListaParaEntrega</c> o <c>Entregada</c>; sin
    /// pedidos así, <c>null</c>. Ignora el filtro de sucursal (025/RF-02).
    /// </summary>
    Task<string?> ObtenerUltimoNombreAsync(Guid restauranteId, string telefono, CancellationToken ct);

    /// <summary>
    /// Pedidos del teléfono en el canal, en la sucursal del contexto y en cualquier estado, creados estrictamente
    /// después de <paramref name="desde"/> (025/RF-16).
    /// </summary>
    Task<int> ContarDeCanalDesdeAsync(string telefono, CanalPedido canal, DateTimeOffset desde, CancellationToken ct);

    /// <summary>Zona horaria (IANA) de la sucursal del contexto.</summary>
    Task<string> ObtenerZonaHorariaSucursalAsync(CancellationToken ct);

    /// <summary>Nombre y zona horaria (IANA) de la sucursal del contexto, para el ticket de impresión (022/RF-05).</summary>
    Task<DatosTicketSucursal> ObtenerDatosTicketSucursalAsync(CancellationToken ct);

    /// <summary>Descarta el seguimiento de cambios: las siguientes lecturas traen la versión vigente de la base (017/RNF-05).</summary>
    void DescartarCambios();

    void Agregar(Pedido pedido);

    /// <summary>Ejecuta el trabajo en una transacción; si lanza, se revierte.</summary>
    Task<T> EnTransaccionAsync<T>(Func<CancellationToken, Task<T>> trabajo, CancellationToken ct);

    /// <summary>
    /// Guarda; lanza <c>PedidoDuplicadoException</c> si la clave de idempotencia ya existe en la sucursal y
    /// <c>ConflictoConcurrenciaException</c> si otro proceso cambió el pedido (017/RNF-05).
    /// </summary>
    Task GuardarCambiosAsync(CancellationToken ct);
}
