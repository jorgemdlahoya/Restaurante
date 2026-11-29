using System.Text.Json.Serialization;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Restaurante.Application.Features.GruposModificadores;
using Restaurante.Application.Features.GruposModificadores.CambiarEstadoGrupo;
using Restaurante.Application.Features.GruposModificadores.CrearGrupo;
using Restaurante.Application.Features.GruposModificadores.EditarGrupo;
using Restaurante.Application.Features.GruposModificadores.EliminarGrupo;
using Restaurante.Application.Features.GruposModificadores.ListarGrupos;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Filtros;

namespace Restaurante.WebApi.Controllers;

/// <summary>Cuerpo del alta de grupo. Las propiedades son anulables para que los faltantes los valide FluentValidation.</summary>
public sealed record GrupoPeticion(
    string? Nombre,
    // MVC lee JSON con las opciones Web (un "2" entre comillas se aceptaría como número): el mínimo y el máximo son sólo numéricos.
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] int? Minimo,
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] int? Maximo);

[ApiController]
[Route("api/r/{slug}/grupos-modificadores")]
[RequiereRol(Rol.AdministradorGeneral)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")] // Restaurante no disponible
public sealed class GruposModificadoresController(IMediator mediador) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<GrupoModificadoresDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<GrupoModificadoresDto>>> Listar(string slug, CancellationToken ct) =>
        Ok(await mediador.Send(new ListarGruposQuery(), ct));

    [HttpPost]
    [ProducesResponseType<GrupoModificadoresDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<GrupoModificadoresDto>> Crear(
        string slug, GrupoPeticion peticion, CancellationToken ct)
    {
        var grupo = await mediador.Send(
            new CrearGrupoCommand(new DatosGrupoDto(peticion.Nombre, peticion.Minimo, peticion.Maximo)), ct);
        return Created($"/api/r/{slug.ToLowerInvariant()}/grupos-modificadores/{grupo.Id}", grupo);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<GrupoModificadoresDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<GrupoModificadoresDto>> Editar(
        string slug, Guid id, GrupoPeticion peticion, CancellationToken ct) =>
        Ok(await mediador.Send(
            new EditarGrupoCommand(id, new DatosGrupoDto(peticion.Nombre, peticion.Minimo, peticion.Maximo)), ct));

    [HttpPut("{id:guid}/estado")]
    [ProducesResponseType<GrupoModificadoresDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<GrupoModificadoresDto>> CambiarEstado(
        string slug, Guid id, CambiarEstadoPeticion peticion, CancellationToken ct) =>
        Ok(await mediador.Send(new CambiarEstadoGrupoCommand(id, peticion.Activo), ct));

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")] // Grupo en uso
    public async Task<IActionResult> Eliminar(string slug, Guid id, CancellationToken ct)
    {
        await mediador.Send(new EliminarGrupoCommand(id), ct);
        return NoContent();
    }
}
