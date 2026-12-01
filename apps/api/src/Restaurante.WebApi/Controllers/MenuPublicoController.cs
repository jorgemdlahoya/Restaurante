using MediatR;
using Microsoft.AspNetCore.Mvc;
using Restaurante.Application.Features.MenuPublico;
using Restaurante.Application.Features.MenuPublico.ObtenerMenuPublico;
using Restaurante.WebApi.Filtros;

namespace Restaurante.WebApi.Controllers;

/// <summary>Menú público de una sucursal (sin token); los middlewares fijan restaurante y sucursal desde la ruta.</summary>
[ApiController]
[Route("api/r/{slug}/s/{sucursal}")]
public sealed class MenuPublicoController(IMediator mediador) : ControllerBase
{
    [HttpGet("menu")]
    [EndpointAnonimo]
    [ProducesResponseType<MenuPublicoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")] // Restaurante o sucursal no disponible
    public async Task<ActionResult<MenuPublicoDto>> Obtener(CancellationToken ct) =>
        Ok(await mediador.Send(new ObtenerMenuPublicoQuery(), ct));
}
