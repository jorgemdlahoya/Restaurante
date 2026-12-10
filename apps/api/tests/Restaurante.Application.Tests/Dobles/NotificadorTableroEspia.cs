using Restaurante.Application.Abstracciones;

namespace Restaurante.Application.Tests.Dobles;

/// <summary>Doble de <see cref="INotificadorTablero"/> que registra los avisos; con <see cref="Fallar"/> lanza.</summary>
public sealed class NotificadorTableroEspia : INotificadorTablero
{
    public sealed record Aviso(Guid RestauranteId, Guid SucursalId, Guid PedidoId, TipoCambioTablero Tipo);

    public List<Aviso> Avisos { get; } = [];

    /// <summary>Si es <c>true</c>, cada aviso lanza (simula un notificador que incumple su contrato).</summary>
    public bool Fallar { get; set; }

    /// <summary>Se ejecuta al recibir cada aviso (p. ej. para comprobar que ya se guardó).</summary>
    public Action? AlAvisar { get; set; }

    public Task PedidoCambioAsync(
        Guid restauranteId, Guid sucursalId, Guid pedidoId, TipoCambioTablero tipo, CancellationToken ct)
    {
        Avisos.Add(new Aviso(restauranteId, sucursalId, pedidoId, tipo));
        AlAvisar?.Invoke();
        return Fallar ? throw new InvalidOperationException("Fallo simulado del notificador") : Task.CompletedTask;
    }
}
