using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Pedidos.Verificacion;

/// <summary>
/// Envío del código de confirmación por WhatsApp y límite de envíos por teléfono (016/RF-01, RF-03, RF-11). Lo usan
/// el registro del pedido y el reenvío del código.
/// </summary>
public sealed class ServicioCodigoPedido(
    IEnviadorWhatsApp enviador,
    IVerificacionPedidoRepository verificaciones,
    ISucursalRepository sucursales,
    IRestauranteRepository restaurantes,
    IReloj reloj,
    ILogger<ServicioCodigoPedido> logger)
{
    /// <summary>Envíos con éxito permitidos por teléfono y restaurante dentro de <see cref="Ventana"/>.</summary>
    public const int LimiteEnvios = 5;

    public static readonly TimeSpan Ventana = TimeSpan.FromMinutes(60);

    /// <exception cref="DemasiadasSolicitudesException">Ya hubo <see cref="LimiteEnvios"/> envíos con éxito en la ventana.</exception>
    public async Task ComprobarLimiteAsync(string telefono, DateTimeOffset ahora, CancellationToken ct)
    {
        var recientes = await verificaciones.ContarEnviosRecientesAsync(telefono, ahora - Ventana, ct);
        if (recientes >= LimiteEnvios)
        {
            throw new DemasiadasSolicitudesException(MensajesVerificacion.DemasiadosCodigos);
        }
    }

    /// <summary>
    /// Envía el código desde el WhatsApp de la sucursal del pedido y anota el resultado (fila de envío y
    /// <see cref="VerificacionPedido.RegistrarEnvio"/>) en un guardado aparte. Un fallo o una excepción del enviador se
    /// registran en el log sin el código y devuelven <c>false</c>; un conflicto de concurrencia al anotar se registra y
    /// se ignora (el cliente pudo confirmar mientras tanto).
    /// </summary>
    public async Task<bool> EnviarAsync(Pedido pedido, string codigo, VerificacionPedido verificacion, CancellationToken ct)
    {
        var exito = await IntentarEnviarAsync(pedido, codigo, ct);

        verificaciones.RegistrarEnvio(EnvioCodigo.Crear(
            pedido.RestauranteId, pedido.SucursalId, pedido.Id, pedido.TelefonoCliente, reloj.Ahora, exito));
        verificacion.RegistrarEnvio(exito);
        try
        {
            await verificaciones.GuardarCambiosAsync(ct);
        }
        catch (ConflictoConcurrenciaException)
        {
            logger.LogWarning(
                "No se anotó el envío del código del pedido {PedidoId} de la sucursal {SucursalId}: la verificación cambió mientras se guardaba",
                pedido.Id, pedido.SucursalId);
        }

        return exito;
    }

    private async Task<bool> IntentarEnviarAsync(Pedido pedido, string codigo, CancellationToken ct)
    {
        string motivo;
        try
        {
            var sucursal = await sucursales.ObtenerPorIdAsync(pedido.SucursalId, ct)
                ?? throw new InvalidOperationException("Sucursal del pedido no encontrada.");
            var restaurante = await restaurantes.ObtenerPorIdAsync(pedido.RestauranteId, ct)
                ?? throw new InvalidOperationException("Restaurante del pedido no encontrado.");
            var texto = MensajeCodigo.Texto(pedido.Numero, restaurante.Nombre, codigo);
            if (await enviador.EnviarAsync(sucursal.WhatsApp, pedido.TelefonoCliente, texto, ct))
            {
                return true;
            }

            motivo = "el enviador no lo aceptó";
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // Una OperationCanceledException sin cancelación pedida (p. ej. el timeout de un HttpClient) es un envío
            // fallido: el pedido ya está guardado y el fallo debe quedar anotado (RF-03, RF-10).
            // Sólo el tipo: el mensaje de la excepción podría incluir el texto con el código (Art. 1.5).
            motivo = ex.GetType().Name;
        }

        logger.LogError(
            "No se pudo enviar el código del pedido {PedidoId} desde la sucursal {SucursalId}: {Motivo}",
            pedido.Id, pedido.SucursalId, motivo);
        return false;
    }
}
