using MediatR;
using Microsoft.AspNetCore.Mvc;
using Restaurante.Application.Features.Pedidos.Verificacion;
using Restaurante.Application.Features.WhatsApp.Buzon;
using Restaurante.WebApi.Filtros;

namespace Restaurante.WebApi.Controllers;

/// <summary>
/// Consulta del buzón simulado de WhatsApp (023/RF-25). Sólo existe con <c>WHATSAPP_MODO_PRUEBAS=true</c> (QA/staging y
/// la suite completa); sin él responde 404 como cualquier ruta inexistente.
/// </summary>
[ApiController]
[Route("api/pruebas/whatsapp")]
public sealed class PruebasWhatsAppController(OpcionesVerificacion opciones, IMediator mediador) : ControllerBase
{
    [HttpGet("mensajes")]
    [EndpointAnonimo]
    [ProducesResponseType<IReadOnlyList<MensajeBuzonWhatsAppDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")] // Teléfono no E.164 mexicano
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")] // Sin WHATSAPP_MODO_PRUEBAS=true
    public async Task<ActionResult<IReadOnlyList<MensajeBuzonWhatsAppDto>>> ListarMensajes(
        [FromQuery] string? telefono, CancellationToken ct)
    {
        if (!opciones.ModoPruebas)
        {
            return NotFound();
        }

        return Ok(await mediador.Send(new ListarBuzonWhatsAppQuery(telefono), ct));
    }
}
