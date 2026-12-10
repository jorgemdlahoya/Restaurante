using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Abstracciones;

/// <summary>Verificaciones de pedidos web y registro de envíos de código (016).</summary>
public interface IVerificacionPedidoRepository
{
    /// <summary>Verificación del pedido en el restaurante y la sucursal del contexto; con seguimiento.</summary>
    Task<VerificacionPedido?> ObtenerPorPedidoAsync(Guid pedidoId, CancellationToken ct);

    void Agregar(VerificacionPedido verificacion);

    void RegistrarEnvio(EnvioCodigo envio);

    /// <summary>
    /// Envíos con éxito a ese teléfono desde <paramref name="desde"/> en todas las sucursales del restaurante del
    /// contexto (016/RF-11).
    /// </summary>
    Task<int> ContarEnviosRecientesAsync(string telefono, DateTimeOffset desde, CancellationToken ct);

    /// <summary>
    /// Guarda todos los cambios pendientes del contexto (también los del pedido); lanza
    /// <c>ConflictoConcurrenciaException</c> si otro proceso cambió alguna de las filas desde que se leyó.
    /// </summary>
    Task GuardarCambiosAsync(CancellationToken ct);

    /// <summary>Descarta todo el seguimiento (también el de los pedidos) para volver a leer tras un conflicto.</summary>
    void Recargar();
}
