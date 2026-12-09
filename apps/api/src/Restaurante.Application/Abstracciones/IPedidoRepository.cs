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

    void Agregar(Pedido pedido);

    /// <summary>Ejecuta el trabajo en una transacción; si lanza, se revierte.</summary>
    Task<T> EnTransaccionAsync<T>(Func<CancellationToken, Task<T>> trabajo, CancellationToken ct);

    /// <summary>Guarda; lanza <c>PedidoDuplicadoException</c> si la clave de idempotencia ya existe en la sucursal.</summary>
    Task GuardarCambiosAsync(CancellationToken ct);
}
