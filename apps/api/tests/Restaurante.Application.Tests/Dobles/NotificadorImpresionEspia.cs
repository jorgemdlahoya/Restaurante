using Restaurante.Application.Abstracciones;

namespace Restaurante.Application.Tests.Dobles;

/// <summary>Doble de <see cref="INotificadorImpresion"/> que registra los avisos; con <see cref="Fallar"/> lanza.</summary>
public sealed class NotificadorImpresionEspia : INotificadorImpresion
{
    public sealed record Aviso(Guid RestauranteId, Guid SucursalId, Guid PedidoId, CancellationToken Token);

    public List<Aviso> Avisos { get; } = [];

    /// <summary>Si es <c>true</c>, cada aviso lanza (simula un notificador que incumple su contrato).</summary>
    public bool Fallar { get; set; }

    public Task NuevoPedidoGuardadoAsync(Guid restauranteId, Guid sucursalId, Guid pedidoId, CancellationToken ct)
    {
        Avisos.Add(new Aviso(restauranteId, sucursalId, pedidoId, ct));
        return Fallar ? throw new InvalidOperationException("Fallo simulado del notificador") : Task.CompletedTask;
    }
}
