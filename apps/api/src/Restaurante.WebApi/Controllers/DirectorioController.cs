using MediatR;
using Microsoft.AspNetCore.Mvc;
using Restaurante.Application.Features.Directorio;
using Restaurante.Application.Features.Directorio.ObtenerDirectorio;
using Restaurante.WebApi.Filtros;

namespace Restaurante.WebApi.Controllers;

/// <summary>Directorio público de sucursales activas de un restaurante (sin token); el middleware fija el restaurante desde la ruta.</summary>
[ApiController]
[Route("api/r/{slug}")]
public sealed class DirectorioController(IMediator mediador) : ControllerBase
{
    [HttpGet("directorio")]
    [EndpointAnonimo]
    [ProducesResponseType<IReadOnlyList<DirectorioSucursalDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")] // Restaurante no disponible
    public async Task<ActionResult<IReadOnlyList<DirectorioSucursalDto>>> Listar(CancellationToken ct) =>
        Ok(await mediador.Send(new ObtenerDirectorioQuery(), ct));
}
