using MediatR;
using Microsoft.AspNetCore.Mvc;
using Restaurante.Application.Features.Tablero.ObtenerTableroCaja;
using Restaurante.Application.Features.Tablero.ObtenerTableroCocina;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Filtros;

namespace Restaurante.WebApi.Controllers;

/// <summary>Tablero de Cocina y Caja de una sucursal; el middleware fija su contexto desde la ruta (017).</summary>
[ApiController]
[Route("api/r/{slug}/s/{sucursal}/tablero")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")] // Sucursal no disponible
public sealed class TableroController(IMediator mediador) : ControllerBase
{
    /// <summary>Pedidos por preparar (Confirmada y EnPreparacion), del más antiguo al más reciente (017/RF-01, RF-02).</summary>
    [HttpGet("cocina")]
    [RequiereRol(Rol.AdministradorGeneral, Rol.AdministradorSucursal, Rol.Cocinero)]
    [ProducesResponseType<TableroCocinaDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<TableroCocinaDto>> Cocina(CancellationToken ct) =>
        Ok(await mediador.Send(new ObtenerTableroCocinaQuery(), ct));

    /// <summary>Pedidos activos con cliente, total y pago, del más antiguo al más reciente (017/RF-10, RF-11).</summary>
    [HttpGet("caja")]
    [RequiereRol(Rol.AdministradorGeneral, Rol.AdministradorSucursal, Rol.Cajero)]
    [ProducesResponseType<TableroCajaDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<TableroCajaDto>> Caja(CancellationToken ct) =>
        Ok(await mediador.Send(new ObtenerTableroCajaQuery(), ct));
}
