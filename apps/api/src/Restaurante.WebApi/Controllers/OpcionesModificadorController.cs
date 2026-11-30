using System.Text.Json.Serialization;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Restaurante.Application.Features.OpcionesModificador;
using Restaurante.Application.Features.OpcionesModificador.CambiarEstadoOpcion;
using Restaurante.Application.Features.OpcionesModificador.CrearOpcion;
using Restaurante.Application.Features.OpcionesModificador.EditarOpcion;
using Restaurante.Application.Features.OpcionesModificador.EliminarOpcion;
using Restaurante.Application.Features.OpcionesModificador.ListarOpciones;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Filtros;

namespace Restaurante.WebApi.Controllers;

/// <summary>Cuerpo del alta de opción. Las propiedades son anulables para que los faltantes los valide FluentValidation.</summary>
public sealed record OpcionPeticion(
    string? Nombre,
    // MVC lee JSON con las opciones Web (un "10" entre comillas se aceptaría como número): el costo y el orden son sólo numéricos.
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] decimal? PrecioExtra,
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] int? Orden);

/// <summary>Cuerpo del cambio de estado de una opción (activar/desactivar).</summary>
public sealed record CambiarEstadoOpcionPeticion(bool? Activa);

[ApiController]
[Route("api/r/{slug}")]
[RequiereRol(Rol.AdministradorGeneral)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")] // Restaurante, grupo u opción no disponible
public sealed class OpcionesModificadorController(IMediator mediador) : ControllerBase
{
    [HttpGet("grupos-modificadores/{grupoId:guid}/opciones")]
    [ProducesResponseType<IReadOnlyList<OpcionDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<OpcionDto>>> Listar(string slug, Guid grupoId, CancellationToken ct) =>
        Ok(await mediador.Send(new ListarOpcionesQuery(grupoId), ct));

    [HttpPost("grupos-modificadores/{grupoId:guid}/opciones")]
    [ProducesResponseType<OpcionDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<OpcionDto>> Crear(
        string slug, Guid grupoId, OpcionPeticion peticion, CancellationToken ct)
    {
        var opcion = await mediador.Send(
            new CrearOpcionCommand(grupoId, new DatosOpcionDto(peticion.Nombre, peticion.PrecioExtra, peticion.Orden)), ct);
        return Created($"/api/r/{slug.ToLowerInvariant()}/opciones/{opcion.Id}", opcion);
    }

    [HttpPut("opciones/{id:guid}")]
    [ProducesResponseType<OpcionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<OpcionDto>> Editar(string slug, Guid id, OpcionPeticion peticion, CancellationToken ct) =>
        Ok(await mediador.Send(
            new EditarOpcionCommand(id, new DatosOpcionDto(peticion.Nombre, peticion.PrecioExtra, peticion.Orden)), ct));

    [HttpPut("opciones/{id:guid}/estado")]
    [ProducesResponseType<OpcionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<OpcionDto>> CambiarEstado(
        string slug, Guid id, CambiarEstadoOpcionPeticion peticion, CancellationToken ct) =>
        Ok(await mediador.Send(new CambiarEstadoOpcionCommand(id, peticion.Activa), ct));

    [HttpDelete("opciones/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Eliminar(string slug, Guid id, CancellationToken ct)
    {
        await mediador.Send(new EliminarOpcionCommand(id), ct);
        return NoContent();
    }
}
