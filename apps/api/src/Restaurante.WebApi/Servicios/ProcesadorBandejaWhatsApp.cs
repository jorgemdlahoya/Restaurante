using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Bot;
using Restaurante.Application.Features.WhatsApp.Buzon;
using Restaurante.Application.Features.WhatsApp.Carrito;
using Restaurante.Domain.WhatsApp;
using Restaurante.WebApi.Seguridad;

namespace Restaurante.WebApi.Servicios;

/// <summary>
/// Una vuelta del proceso de la bandeja de entrada de WhatsApp (023/RF-07, RF-26): atiende los mensajes pendientes en
/// orden por conversación, cada uno en su propio ámbito de DI con el restaurante y la sucursal del mensaje, y purga el
/// buzón como máximo una vez por minuto. Un fallo cuenta un intento y retiene los siguientes de esa conversación.
/// Art. 1.5: el registro lleva sólo ids y el tipo de la excepción, nunca teléfonos ni textos.
/// </summary>
public sealed class ProcesadorBandejaWhatsApp(
    IServiceScopeFactory ambitos, TimeProvider tiempo, ILogger<ProcesadorBandejaWhatsApp> log)
{
    public const int TamanoLote = 50;
    public static readonly TimeSpan PeriodoPurga = TimeSpan.FromMinutes(1);

    private DateTimeOffset? _ultimaPurga;

    /// <summary>Atiende un lote y purga el buzón si toca; devuelve cuántos mensajes se atendieron.</summary>
    public async Task<int> ProcesarVueltaAsync(CancellationToken ct)
    {
        var atendidos = 0;
        IReadOnlyList<MensajeEntranteWhatsApp> pendientes;
        await using (var ambitoLectura = ambitos.CreateAsyncScope())
        {
            // Sin contexto de restaurante ni de sucursal: la lectura atiende a todas las sucursales.
            pendientes = await ambitoLectura.ServiceProvider.GetRequiredService<IBandejaWhatsAppRepository>()
                .ListarPendientesAsync(TamanoLote, ct);
        }

        var retenidas = new HashSet<(Guid SucursalId, string Telefono)>();
        foreach (var pendiente in pendientes)
        {
            if (retenidas.Contains((pendiente.SucursalId, pendiente.Telefono)))
            {
                continue;
            }

            try
            {
                await AtenderAsync(pendiente, ct);
                atendidos++;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Incluye DbUpdateConcurrencyException (xmin): cuenta un intento y se reintenta en la siguiente vuelta.
                retenidas.Add((pendiente.SucursalId, pendiente.Telefono));
                log.LogWarning(
                    "Falló la atención del mensaje {MensajeId} de la bandeja de WhatsApp ({TipoExcepcion})",
                    pendiente.Id, ex.GetType().Name);
                await RegistrarFalloAsync(pendiente.Id, ct);
            }
        }

        await PurgarSiTocaAsync(ct);
        return atendidos;
    }

    private async Task AtenderAsync(MensajeEntranteWhatsApp mensaje, CancellationToken ct)
    {
        await using var ambito = ambitos.CreateAsyncScope();
        var proveedor = ambito.ServiceProvider;
        proveedor.GetRequiredService<ContextoRestaurante>().Establecer(mensaje.RestauranteId);
        proveedor.GetRequiredService<ContextoSucursal>().Establecer(mensaje.SucursalId);
        await proveedor.GetRequiredService<ISender>().Send(new AtenderMensajeWhatsAppCommand(mensaje.Id), ct);
    }

    private async Task RegistrarFalloAsync(Guid mensajeId, CancellationToken ct)
    {
        try
        {
            await using var ambito = ambitos.CreateAsyncScope();
            await ambito.ServiceProvider.GetRequiredService<IBandejaWhatsAppRepository>()
                .RegistrarFalloAsync(mensajeId, tiempo.GetUtcNow(), ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            log.LogError(
                "No se pudo registrar el fallo del mensaje {MensajeId} de la bandeja de WhatsApp ({TipoExcepcion})",
                mensajeId, ex.GetType().Name);
        }
    }

    private async Task PurgarSiTocaAsync(CancellationToken ct)
    {
        var ahora = tiempo.GetUtcNow();
        if (_ultimaPurga is { } ultima && ahora - ultima < PeriodoPurga)
        {
            return;
        }

        // Se marca antes de purgar: una purga que falla se reintenta al minuto, no en cada vuelta de 2 s.
        _ultimaPurga = ahora;
        // Cada purga en su propio ámbito y sin contexto de restaurante ni de sucursal (atienden a todos los tenants);
        // si una falla, la otra corre igual.
        try
        {
            await using var ambito = ambitos.CreateAsyncScope();
            var purgados = await ambito.ServiceProvider.GetRequiredService<ISender>()
                .Send(new PurgarBuzonWhatsAppCommand(), ct);
            if (purgados > 0)
            {
                log.LogInformation("Purga del buzón de WhatsApp: {Purgados} mensajes borrados", purgados);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            log.LogError("Falló la purga del buzón de WhatsApp ({TipoExcepcion})", ex.GetType().Name);
        }

        try
        {
            await using var ambito = ambitos.CreateAsyncScope();
            var purgados = await ambito.ServiceProvider.GetRequiredService<ISender>()
                .Send(new PurgarCarritosWhatsAppCommand(), ct);
            if (purgados > 0)
            {
                log.LogInformation("Purga de carritos de WhatsApp: {Purgados} carritos borrados", purgados);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            log.LogError("Falló la purga de carritos de WhatsApp ({TipoExcepcion})", ex.GetType().Name);
        }
    }
}
