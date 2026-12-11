using MediatR;
using Microsoft.AspNetCore.Mvc;
using Restaurante.Application.Features.Impresoras;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Filtros;

namespace Restaurante.WebApi.Controllers;

/// <summary>Cuerpo del alta y la edición de una impresora; <c>Ancho</c> es 58 u 80 (58 si se omite).</summary>
public sealed record DatosImpresoraPeticion(string? Nombre, int? Ancho, IReadOnlyList<string>? Estaciones);

/// <summary>
/// Impresoras (teléfonos con la app de impresión) de una sucursal; el middleware fija su contexto desde la ruta.
/// Sólo los administradores general y de sucursal las gestionan; una sucursal ajena responde 404 (Art. 12).
/// </summary>
[ApiController]
[Route("api/r/{slug}/s/{sucursal}/impresoras")]
[RequiereRol(Rol.AdministradorGeneral, Rol.AdministradorSucursal)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")] // Sucursal o impresora no disponible
public sealed class ImpresorasController(IMediator mediador) : ControllerBase
{
    /// <summary>Impresoras activas de la sucursal, por nombre; nunca incluye el código de vinculación (021/RF-01, RF-07).</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ImpresoraDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ImpresoraDto>>> Listar(CancellationToken ct) =>
        Ok(await mediador.Send(new ListarImpresorasQuery(), ct));

    /// <summary>Registra una impresora y devuelve su código de vinculación en claro, una sola vez (021/RF-02, RF-03).</summary>
    [HttpPost]
    [ProducesResponseType<ImpresoraConCodigoDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")] // Nombre repetido
    public async Task<ActionResult<ImpresoraConCodigoDto>> Crear(
        string slug, string sucursal, DatosImpresoraPeticion peticion, CancellationToken ct)
    {
        var creada = await mediador.Send(
            new CrearImpresoraCommand(peticion.Nombre!, peticion.Ancho, peticion.Estaciones!), ct);
        return Created($"/api/r/{slug}/s/{sucursal}/impresoras/{creada.Id}", creada);
    }

    /// <summary>Cambia nombre, ancho y estaciones; no toca el código de vinculación (021/RF-04).</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<ImpresoraDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")] // Nombre repetido
    public async Task<ActionResult<ImpresoraDto>> Editar(
        string slug, string sucursal, Guid id, DatosImpresoraPeticion peticion, CancellationToken ct) =>
        Ok(await mediador.Send(new EditarImpresoraCommand(id, peticion.Nombre!, peticion.Ancho, peticion.Estaciones!), ct));

    /// <summary>Regenera el código de vinculación: el anterior deja de valer y el nuevo se muestra una sola vez (021/RF-05).</summary>
    [HttpPost("{id:guid}/codigo")]
    [ProducesResponseType<ImpresoraConCodigoDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ImpresoraConCodigoDto>> RegenerarCodigo(
        string slug, string sucursal, Guid id, CancellationToken ct) =>
        Ok(await mediador.Send(new RegenerarCodigoImpresoraCommand(id), ct));

    /// <summary>Da de baja la impresora (borrado lógico): su teléfono deja de imprimir y el nombre queda libre (021/RF-06).</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DarDeBaja(string slug, string sucursal, Guid id, CancellationToken ct)
    {
        await mediador.Send(new DarDeBajaImpresoraCommand(id), ct);
        return NoContent();
    }
}
