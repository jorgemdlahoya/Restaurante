using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Mensajes;

namespace Restaurante.Infrastructure.WhatsApp;

/// <summary>
/// Envía cada respuesta del bot por la Cloud API desde el <c>PhoneNumberId</c> de la sucursal, sin guardarla en el
/// buzón (031/RF-08). Un fallo no se propaga: deja en el log sólo la sucursal, el teléfono enmascarado, el tipo de
/// mensaje y el código de error de Meta (031/RF-09, Art. 1.5).
/// </summary>
public sealed class MensajeroWhatsAppCloud(
    ISucursalRepository sucursales, ClienteCloudApiWhatsApp cliente, ILogger<MensajeroWhatsAppCloud> logger)
    : IMensajeroWhatsApp
{
    public async Task EnviarAsync(
        Guid restauranteId, Guid sucursalId, string telefono, MensajeSalienteWhatsApp mensaje, CancellationToken ct)
    {
        var tipo = SerializadorMensajeWhatsApp.Tipo(mensaje);

        try
        {
            var sucursal = await sucursales.ObtenerPorIdAsync(sucursalId, ct);
            if (string.IsNullOrWhiteSpace(sucursal?.PhoneNumberId))
            {
                RegistrarFallo(sucursalId, telefono, tipo, null);
                return;
            }

            var resultado = await cliente.EnviarAsync(
                sucursal.PhoneNumberId, SerializadorMensajeWhatsApp.Serializar(telefono, mensaje), ct);
            if (!resultado.Exito)
            {
                RegistrarFallo(sucursalId, telefono, tipo, resultado.CodigoErrorMeta);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Sólo el nombre del tipo: el mensaje de la excepción podría llevar datos (Art. 1.5).
            RegistrarFallo(sucursalId, telefono, tipo, null, ex.GetType().Name);
        }
    }

    private void RegistrarFallo(
        Guid sucursalId, string telefono, string tipo, int? codigoErrorMeta, string? tipoExcepcion = null) =>
        logger.LogWarning(
            "No se pudo enviar el mensaje {TipoMensaje} del bot de la sucursal {SucursalId} a {TelefonoEnmascarado} "
            + "(código de Meta: {CodigoErrorMeta}; excepción: {TipoExcepcion})",
            tipo, sucursalId, EnviadorWhatsAppRegistro.EnmascararTelefono(telefono), codigoErrorMeta, tipoExcepcion);
}
