using MediatR;
using Microsoft.AspNetCore.Mvc;
using Restaurante.Application.Features.GruposModificadores;
using Restaurante.Application.Features.GruposModificadores.DesvincularGrupoDePlatillo;
using Restaurante.Application.Features.GruposModificadores.DesvincularGrupoDeVariante;
using Restaurante.Application.Features.GruposModificadores.ObtenerGruposDePlatillo;
using Restaurante.Application.Features.GruposModificadores.ObtenerGruposDeVariante;
using Restaurante.Application.Features.GruposModificadores.VincularGrupoAPlatillo;
using Restaurante.Application.Features.GruposModificadores.VincularGrupoAVariante;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Filtros;

namespace Restaurante.WebApi.Controllers;

/// <summary>Cuerpo del vínculo. <c>GrupoId</c> es anulable para que su ausencia la valide FluentValidation.</summary>
public sealed record VinculoPeticion(Guid? GrupoId);

/// <summary>Vincula, desvincula y consulta grupos de modificadores de platillos y variantes (009/RF-10 a RF-17).</summary>
[ApiController]
[Route("api/r/{slug}")]
[RequiereRol(Rol.AdministradorGeneral)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")] // Destino, grupo o vínculo
public sealed class ModificadoresMenuController(IMediator mediador) : ControllerBase
{
    [HttpGet("platillos/{platilloId:guid}/grupos-modificadores")]
    [ProducesResponseType<GruposDePlatilloDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<GruposDePlatilloDto>> ObtenerDePlatillo(
        string slug, Guid platilloId, CancellationToken ct) =>
        Ok(await mediador.Send(new ObtenerGruposDePlatilloQuery(platilloId), ct));

    [HttpGet("variantes/{varianteId:guid}/grupos-modificadores")]
    [ProducesResponseType<IReadOnlyList<GrupoModificadoresDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<GrupoModificadoresDto>>> ObtenerDeVariante(
        string slug, Guid varianteId, CancellationToken ct) =>
        Ok(await mediador.Send(new ObtenerGruposDeVarianteQuery(varianteId), ct));

    [HttpPost("platillos/{platilloId:guid}/grupos-modificadores")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> VincularAPlatillo(
        string slug, Guid platilloId, VinculoPeticion peticion, CancellationToken ct)
    {
        await mediador.Send(new VincularGrupoAPlatilloCommand(platilloId, peticion.GrupoId), ct);
        return StatusCode(StatusCodes.Status201Created);
    }

    [HttpDelete("platillos/{platilloId:guid}/grupos-modificadores/{grupoId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DesvincularDePlatillo(
        string slug, Guid platilloId, Guid grupoId, CancellationToken ct)
    {
        await mediador.Send(new DesvincularGrupoDePlatilloCommand(platilloId, grupoId), ct);
        return NoContent();
    }

    [HttpPost("variantes/{varianteId:guid}/grupos-modificadores")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> VincularAVariante(
        string slug, Guid varianteId, VinculoPeticion peticion, CancellationToken ct)
    {
        await mediador.Send(new VincularGrupoAVarianteCommand(varianteId, peticion.GrupoId), ct);
        return StatusCode(StatusCodes.Status201Created);
    }

    [HttpDelete("variantes/{varianteId:guid}/grupos-modificadores/{grupoId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DesvincularDeVariante(
        string slug, Guid varianteId, Guid grupoId, CancellationToken ct)
    {
        await mediador.Send(new DesvincularGrupoDeVarianteCommand(varianteId, grupoId), ct);
        return NoContent();
    }
}
