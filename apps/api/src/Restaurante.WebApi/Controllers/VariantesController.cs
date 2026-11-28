using System.Text.Json.Serialization;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Restaurante.Application.Features.Variantes;
using Restaurante.Application.Features.Variantes.CambiarEstadoVariante;
using Restaurante.Application.Features.Variantes.CrearVariante;
using Restaurante.Application.Features.Variantes.EditarVariante;
using Restaurante.Application.Features.Variantes.EliminarVariante;
using Restaurante.Application.Features.Variantes.ListarVariantes;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Filtros;

namespace Restaurante.WebApi.Controllers;

/// <summary>Cuerpo del alta de variante. Las propiedades son anulables para que los faltantes los valide FluentValidation.</summary>
public sealed record CrearVariantePeticion(
    string? Nombre,
    // MVC lee JSON con las opciones Web (un "45" entre comillas se aceptaría como número): el precio es sólo numérico.
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] decimal? Precio,
    string? Sku);

/// <summary>Cuerpo de la edición: los mismos campos que el alta.</summary>
public sealed record EditarVariantePeticion(
    string? Nombre,
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] decimal? Precio,
    string? Sku);

public sealed record CambiarEstadoVariantePeticion(bool? Activa);

[ApiController]
[Route("api/r/{slug}")]
[RequiereRol(Rol.AdministradorGeneral)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")] // Restaurante, platillo o variante no disponibles
public sealed class VariantesController(IMediator mediador) : ControllerBase
{
    [HttpGet("platillos/{platilloId:guid}/variantes")]
    [ProducesResponseType<IReadOnlyList<VarianteDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<VarianteDto>>> Listar(
        string slug, Guid platilloId, CancellationToken ct) =>
        Ok(await mediador.Send(new ListarVariantesQuery(platilloId), ct));

    [HttpPut("variantes/{id:guid}")]
    [ProducesResponseType<VarianteDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<VarianteDto>> Editar(
        string slug, Guid id, EditarVariantePeticion peticion, CancellationToken ct) =>
        Ok(await mediador.Send(
            new EditarVarianteCommand(id, new DatosVarianteDto(peticion.Nombre, peticion.Precio, peticion.Sku)), ct));

    [HttpPut("variantes/{id:guid}/estado")]
    [ProducesResponseType<VarianteDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<VarianteDto>> CambiarEstado(
        string slug, Guid id, CambiarEstadoVariantePeticion peticion, CancellationToken ct) =>
        Ok(await mediador.Send(new CambiarEstadoVarianteCommand(id, peticion.Activa), ct));

    [HttpDelete("variantes/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")] // Única variante del platillo
    public async Task<IActionResult> Eliminar(string slug, Guid id, CancellationToken ct)
    {
        await mediador.Send(new EliminarVarianteCommand(id), ct);
        return NoContent();
    }

    [HttpPost("platillos/{platilloId:guid}/variantes")]
    [ProducesResponseType<VarianteDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<VarianteDto>> Crear(
        string slug, Guid platilloId, CrearVariantePeticion peticion, CancellationToken ct)
    {
        var variante = await mediador.Send(
            new CrearVarianteCommand(platilloId, new DatosVarianteDto(peticion.Nombre, peticion.Precio, peticion.Sku)), ct);
        return Created($"/api/r/{slug.ToLowerInvariant()}/variantes/{variante.Id}", variante);
    }
}
