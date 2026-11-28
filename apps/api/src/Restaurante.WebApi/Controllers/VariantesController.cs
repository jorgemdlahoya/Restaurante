using System.Text.Json.Serialization;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Restaurante.Application.Features.Variantes;
using Restaurante.Application.Features.Variantes.CrearVariante;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Filtros;

namespace Restaurante.WebApi.Controllers;

/// <summary>Cuerpo del alta de variante. Las propiedades son anulables para que los faltantes los valide FluentValidation.</summary>
public sealed record CrearVariantePeticion(
    string? Nombre,
    // MVC lee JSON con las opciones Web (un "45" entre comillas se aceptaría como número): el precio es sólo numérico.
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] decimal? Precio,
    string? Sku);

[ApiController]
[Route("api/r/{slug}")]
[RequiereRol(Rol.AdministradorGeneral)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")] // Restaurante, platillo o variante no disponibles
public sealed class VariantesController(IMediator mediador) : ControllerBase
{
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
