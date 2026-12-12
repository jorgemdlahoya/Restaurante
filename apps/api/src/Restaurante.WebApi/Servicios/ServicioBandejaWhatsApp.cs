namespace Restaurante.WebApi.Servicios;

/// <summary>
/// Proceso en segundo plano que cada <see cref="Periodo"/> llama a <see cref="ProcesadorBandejaWhatsApp"/> (023/RF-07).
/// Una vuelta que falla se registra y no detiene el servicio. Las pruebas del API lo quitan (<c>FabricaApi</c>) y llaman
/// al procesador a mano.
/// </summary>
public sealed class ServicioBandejaWhatsApp(
    ProcesadorBandejaWhatsApp procesador, TimeProvider tiempo, ILogger<ServicioBandejaWhatsApp> log) : BackgroundService
{
    public static readonly TimeSpan Periodo = TimeSpan.FromSeconds(2);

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
            var atendidos = await procesador.ProcesarVueltaAsync(ct);
            if (atendidos > 0)
            {
                log.LogInformation("Bandeja de WhatsApp: {Atendidos} mensajes atendidos", atendidos);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            log.LogError("Falló una vuelta de la bandeja de WhatsApp ({TipoExcepcion}); se reintenta en {Periodo}",
                ex.GetType().Name, Periodo);
        }
    }
}
