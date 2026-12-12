using System.Security.Cryptography;
using System.Text;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Recepcion;
using Restaurante.WebApi.Filtros;

namespace Restaurante.WebApi.Controllers;

/// <summary>
/// Webhook de la Cloud API de WhatsApp (023/RF-01..RF-04, RF-08). Anónimo: Meta no manda token; el <c>GET</c> se
/// protege con <c>WHATSAPP_VERIFY_TOKEN</c> y el <c>POST</c> con la firma <c>X-Hub-Signature-256</c>. Sin ambas variables
/// el webhook no existe (404). La ruta no lleva restaurante ni sucursal: el tenant se resuelve por <c>phone_number_id</c>.
/// Art. 1.5: el registro nunca lleva el cuerpo, teléfonos ni textos.
/// </summary>
[ApiController]
[Route("api/whatsapp/webhook")]
public sealed class WebhookWhatsAppController(
    OpcionesWebhookWhatsApp opciones,
    IVerificadorFirmaWhatsApp verificador,
    IMediator mediador,
    ILogger<WebhookWhatsAppController> log) : ControllerBase
{
    /// <summary>Tope del cuerpo de la notificación: 1 MB.</summary>
    public const int MaximoCuerpoBytes = 1024 * 1024;

    public const string CabeceraFirma = "X-Hub-Signature-256";

    /// <summary>Verificación del webhook que hace Meta al registrarlo: devuelve el <c>hub.challenge</c> como texto.</summary>
    [HttpGet]
    [EndpointAnonimo]
    [Produces("text/plain")]
    [ProducesResponseType<string>(StatusCodes.Status200OK, "text/plain")]
    [ProducesResponseType(StatusCodes.Status403Forbidden)] // Modo o token de verificación incorrectos
    [ProducesResponseType(StatusCodes.Status404NotFound)] // Webhook sin configurar
    public ActionResult<string> Verificar(
        [FromQuery(Name = "hub.mode")] string? modo,
        [FromQuery(Name = "hub.verify_token")] string? token,
        [FromQuery(Name = "hub.challenge")] string? desafio)
    {
        if (!opciones.Habilitado)
        {
            return NotFound();
        }

        var tokenCorrecto = token is not null && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(token), Encoding.UTF8.GetBytes(opciones.TokenVerificacion!));
        if (modo != "subscribe" || !tokenCorrecto || desafio is null)
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        return Content(desafio, "text/plain");
    }

    /// <summary>Recibe una notificación de Meta: valida la firma, la guarda en la bandeja y responde sin procesarla.</summary>
    [HttpPost]
    [EndpointAnonimo]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)] // Firma ausente o incorrecta
    [ProducesResponseType(StatusCodes.Status404NotFound)] // Webhook sin configurar
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)] // Más de 1 MB
    [ProducesResponseType(StatusCodes.Status500InternalServerError)] // No se pudo guardar: Meta reintenta el lote
    public async Task<IActionResult> Recibir(CancellationToken ct)
    {
        if (!opciones.Habilitado)
        {
            return NotFound();
        }

        // Los bytes exactos del cuerpo: la firma se calcula sobre ellos, no sobre un JSON reserializado.
        var cuerpo = await LeerCuerpoAsync(ct);
        if (cuerpo is null)
        {
            return StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        if (!verificador.EsValida(cuerpo, Request.Headers[CabeceraFirma].FirstOrDefault()))
        {
            log.LogWarning("Se rechazó una notificación de WhatsApp con firma ausente o inválida.");
            return Unauthorized();
        }

        try
        {
            await mediador.Send(new RecibirMensajesWhatsAppCommand(Encoding.UTF8.GetString(cuerpo)), ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Sólo el tipo (Art. 1.5): el mensaje de la excepción podría traer datos del cliente.
            log.LogError("No se pudo guardar la notificación de WhatsApp ({TipoExcepcion}).", ex.GetType().Name);
            return StatusCode(StatusCodes.Status500InternalServerError);
        }

        return Ok();
    }

    /// <summary>Lee el cuerpo hasta el tope; <c>null</c> si lo excede.</summary>
    private async Task<byte[]?> LeerCuerpoAsync(CancellationToken ct)
    {
        if (Request.ContentLength > MaximoCuerpoBytes)
        {
            return null;
        }

        using var memoria = new MemoryStream();
        var buffer = new byte[16 * 1024];
        int leidos;
        while ((leidos = await Request.Body.ReadAsync(buffer, ct)) > 0)
        {
            if (memoria.Length + leidos > MaximoCuerpoBytes)
            {
                return null;
            }

            memoria.Write(buffer, 0, leidos);
        }

        return memoria.ToArray();
    }
}
