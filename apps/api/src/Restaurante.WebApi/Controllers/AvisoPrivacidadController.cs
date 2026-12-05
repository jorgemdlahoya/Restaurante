using MediatR;
using Microsoft.AspNetCore.Mvc;
using Restaurante.Application.Features.Privacidad;
using Restaurante.Application.Features.Privacidad.ObtenerAvisoPrivacidad;
using Restaurante.WebApi.Filtros;

namespace Restaurante.WebApi.Controllers;

/// <summary>Aviso de privacidad vigente de un restaurante (sin token); el middleware fija el restaurante desde la ruta.</summary>
[ApiController]
[Route("api/r/{slug}")]
public sealed class AvisoPrivacidadController(IMediator mediador) : ControllerBase
{
    [HttpGet("aviso-privacidad")]
    [EndpointAnonimo]
    [ProducesResponseType<AvisoPrivacidadDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")] // Restaurante o aviso no disponible
    public async Task<ActionResult<AvisoPrivacidadDto>> Obtener(string slug, CancellationToken ct) =>
        Ok(await mediador.Send(new ObtenerAvisoPrivacidadQuery(slug), ct));
}
