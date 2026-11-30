using MediatR;
using Microsoft.AspNetCore.Mvc;
using Restaurante.Application.Features.Disponibilidad;
using Restaurante.Application.Features.Disponibilidad.ObtenerDisponibilidad;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Filtros;

namespace Restaurante.WebApi.Controllers;

/// <summary>Disponibilidad (agotados) de una sucursal; el middleware fija su contexto desde la ruta.</summary>
[ApiController]
[Route("api/r/{slug}/s/{sucursal}/disponibilidad")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")] // Sucursal no disponible
public sealed class DisponibilidadController(IMediator mediador) : ControllerBase
{
    [HttpGet]
    [RequiereRol(Rol.AdministradorGeneral, Rol.AdministradorSucursal, Rol.Cocinero, Rol.Cajero)]
    [ProducesResponseType<DisponibilidadDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<DisponibilidadDto>> Obtener(CancellationToken ct) =>
        Ok(await mediador.Send(new ObtenerDisponibilidadQuery(), ct));
}
