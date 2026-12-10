using MediatR;
using Microsoft.AspNetCore.Mvc;
using Restaurante.Application.Features.Tablero.Acciones;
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

    /// <summary>Cocina inicia la preparación de un pedido Nuevo (017/RF-06).</summary>
    [HttpPost("pedidos/{id:guid}/preparacion")]
    [RequiereRol(Rol.AdministradorGeneral, Rol.AdministradorSucursal, Rol.Cocinero)]
    [ProducesResponseType<AccionTableroDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<AccionTableroDto>> Preparacion(Guid id, CancellationToken ct) =>
        Ok(await mediador.Send(new IniciarPreparacionCommand(id), ct));

    /// <summary>Cocina marca Lista para entregar un pedido En preparación (017/RF-07).</summary>
    [HttpPost("pedidos/{id:guid}/lista")]
    [RequiereRol(Rol.AdministradorGeneral, Rol.AdministradorSucursal, Rol.Cocinero)]
    [ProducesResponseType<AccionTableroDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<AccionTableroDto>> Lista(Guid id, CancellationToken ct) =>
        Ok(await mediador.Send(new MarcarListaCommand(id), ct));

    /// <summary>Caja registra el cobro del pedido (017/RF-13).</summary>
    [HttpPost("pedidos/{id:guid}/pago")]
    [RequiereRol(Rol.AdministradorGeneral, Rol.AdministradorSucursal, Rol.Cajero)]
    [ProducesResponseType<AccionTableroDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<AccionTableroDto>> Pago(Guid id, CancellationToken ct) =>
        Ok(await mediador.Send(new MarcarPagadoCommand(id), ct));

    /// <summary>Caja entrega un pedido Lista para entregar ya pagado (017/RF-14, RF-15).</summary>
    [HttpPost("pedidos/{id:guid}/entrega")]
    [RequiereRol(Rol.AdministradorGeneral, Rol.AdministradorSucursal, Rol.Cajero)]
    [ProducesResponseType<AccionTableroDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<AccionTableroDto>> Entrega(Guid id, CancellationToken ct) =>
        Ok(await mediador.Send(new EntregarPedidoCommand(id), ct));
}
