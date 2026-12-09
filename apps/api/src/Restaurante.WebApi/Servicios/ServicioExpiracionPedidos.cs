using MediatR;
using Restaurante.Application.Features.Pedidos.ExpirarPedidosPendientes;

namespace Restaurante.WebApi.Servicios;

/// <summary>
/// Proceso en segundo plano que cada <see cref="Periodo"/> envía <see cref="ExpirarPedidosPendientesCommand"/> en un
/// ámbito de DI propio (016/RF-12). Una vuelta que falla se registra y no detiene el servicio. Las pruebas del API lo
/// quitan (<c>FabricaApi</c>) y envían el comando a mano.
/// </summary>
public sealed class ServicioExpiracionPedidos(
    IServiceScopeFactory ambitos, TimeProvider tiempo, ILogger<ServicioExpiracionPedidos> log) : BackgroundService
{
    public static readonly TimeSpan Periodo = TimeSpan.FromSeconds(60);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var temporizador = new PeriodicTimer(Periodo, tiempo);
        try
        {
            while (await temporizador.WaitForNextTickAsync(stoppingToken))
            {
                await EjecutarVueltaAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Apagado del host.
        }
    }

    private async Task EjecutarVueltaAsync(CancellationToken ct)
    {
        try
        {
            await using var ambito = ambitos.CreateAsyncScope();
            var expirados = await ambito.ServiceProvider.GetRequiredService<ISender>()
                .Send(new ExpirarPedidosPendientesCommand(), ct);
            if (expirados > 0)
            {
                log.LogInformation("Expiración de pedidos: {Expirados} pedidos expirados", expirados);
            }
            else
            {
                log.LogDebug("Expiración de pedidos: {Expirados} pedidos expirados", expirados);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Falló una vuelta de la expiración de pedidos; se reintenta en {Periodo}", Periodo);
        }
    }
}
