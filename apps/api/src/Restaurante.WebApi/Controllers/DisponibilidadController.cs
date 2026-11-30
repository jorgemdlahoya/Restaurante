using MediatR;
using Microsoft.AspNetCore.Mvc;
using Restaurante.Application.Features.Disponibilidad;
using Restaurante.Application.Features.Disponibilidad.CambiarDisponibilidadPlatillo;
using Restaurante.Application.Features.Disponibilidad.CambiarDisponibilidadVariante;
using Restaurante.Application.Features.Disponibilidad.ObtenerDisponibilidad;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Filtros;

namespace Restaurante.WebApi.Controllers;

public sealed record CambiarDisponibilidadPlatilloPeticion(bool? Agotado);

public sealed record CambiarDisponibilidadVariantePeticion(bool? Agotada);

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

    /// <summary>Marca o desmarca un platillo como agotado en la sucursal; repetir el estado no falla (010/RF-02).</summary>
    [HttpPut("platillos/{platilloId:guid}")]
    [RequiereRol(Rol.AdministradorGeneral, Rol.AdministradorSucursal, Rol.Cocinero)]
    [ProducesResponseType<DisponibilidadPlatilloDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<DisponibilidadPlatilloDto>> CambiarPlatillo(
        string slug, string sucursal, Guid platilloId, CambiarDisponibilidadPlatilloPeticion peticion, CancellationToken ct) =>
        Ok(await mediador.Send(new CambiarDisponibilidadPlatilloCommand(platilloId, peticion.Agotado), ct));

    /// <summary>Marca o desmarca una variante como agotada en la sucursal; repetir el estado no falla (010/RF-03).</summary>
    [HttpPut("variantes/{varianteId:guid}")]
    [RequiereRol(Rol.AdministradorGeneral, Rol.AdministradorSucursal, Rol.Cocinero)]
    [ProducesResponseType<DisponibilidadVarianteEstadoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<DisponibilidadVarianteEstadoDto>> CambiarVariante(
        string slug, string sucursal, Guid varianteId, CambiarDisponibilidadVariantePeticion peticion, CancellationToken ct) =>
        Ok(await mediador.Send(new CambiarDisponibilidadVarianteCommand(varianteId, peticion.Agotada), ct));
}
