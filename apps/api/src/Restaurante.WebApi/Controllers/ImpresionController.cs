using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurante.Application.Features.Impresion;
using Restaurante.WebApi.Seguridad;

namespace Restaurante.WebApi.Controllers;

/// <summary>Cuerpo del resultado de un trabajo: <c>impreso</c> obligatorio (<c>true</c> impreso, <c>false</c> fallido).</summary>
public sealed record ResultadoTrabajoPeticion(bool? Impreso);

/// <summary>
/// Cola de impresión del teléfono de una sucursal (021/RF-13 a RF-18). Se autentica sólo con el código de vinculación en
/// la cabecera <c>X-Codigo-Dispositivo</c> (esquema <c>Dispositivo</c>): sin él, con un código desconocido, de otra
/// sucursal o de una impresora dada de baja, o con sólo un token de usuario, 401 "Dispositivo no autorizado". Un
/// trabajo de otra sucursal o de una estación que la impresora no atiende responde 404 (Art. 12).
/// </summary>
[ApiController]
[Route("api/r/{slug}/s/{sucursal}/impresion/trabajos")]
[Authorize(AuthenticationSchemes = AutenticacionDispositivo.Esquema)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")] // Dispositivo no autorizado
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")] // Sucursal o trabajo no disponible
public sealed class ImpresionController(IMediator mediador) : ControllerBase
{
    /// <summary>
    /// Trabajos disponibles de las estaciones de la impresora —Pendiente, Fallido o con el reclamo de hace más de 2
    /// minutos—, del más antiguo al más reciente (021/RF-14).
    /// </summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<TrabajoImpresionDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TrabajoImpresionDto>>> Listar(CancellationToken ct) =>
        Ok(await mediador.Send(new ListarTrabajosDisponiblesQuery(), ct));

    /// <summary>
    /// Reclama el trabajo: pasa a Enviado a nombre de la impresora y suma un intento; repetirlo responde lo mismo
    /// (021/RF-15). Responde además el campo <c>ticket</c>: los bytes ESC/POS del ticket, en base64, con el ancho del
    /// papel de la impresora (022/RF-01, RF-02). 409 "El trabajo ya lo tomó otro dispositivo." si otro lo tiene vigente
    /// o ya se imprimió (021/RF-16); 409 "El pedido de este trabajo fue cancelado." si el pedido se canceló, sin ticket
    /// (022/RF-12, RF-13).
    /// </summary>
    [HttpPost("{id:guid}/reclamo")]
    [ProducesResponseType<TrabajoReclamadoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<TrabajoReclamadoDto>> Reclamar(Guid id, CancellationToken ct) =>
        Ok(await mediador.Send(new ReclamarTrabajoCommand(id), ct));

    /// <summary>
    /// Informa el resultado del trabajo reclamado: Impreso o Fallido; repetirlo responde lo mismo (021/RF-17). 409 "El
    /// trabajo no está reclamado por este dispositivo." si no está Enviado a su nombre.
    /// </summary>
    [HttpPost("{id:guid}/resultado")]
    [ProducesResponseType<TrabajoImpresionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<TrabajoImpresionDto>> InformarResultado(
        Guid id, ResultadoTrabajoPeticion peticion, CancellationToken ct) =>
        Ok(await mediador.Send(new InformarResultadoTrabajoCommand(id, peticion.Impreso), ct));
}
