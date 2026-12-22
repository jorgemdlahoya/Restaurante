using MediatR;
using Microsoft.AspNetCore.Mvc;
using Restaurante.Application.Features.Tablero.Acciones;
using Restaurante.Application.Features.Tablero.Cancelacion;
using Restaurante.Application.Features.Tablero.ObtenerTableroCaja;
using Restaurante.Application.Features.Tablero.ObtenerTableroCocina;
using Restaurante.Application.Features.Tablero.Reimpresion;
using Restaurante.Domain.Impresion;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Filtros;

namespace Restaurante.WebApi.Controllers;

/// <summary>
/// Cuerpo de la cancelación desde Caja (018/RF-04, RF-06). <c>Motivo</c> es el nombre exacto del enum
/// (<c>"IngredienteAgotado"</c>, …, <c>"Otro"</c>); se recibe como texto para que un valor desconocido no lo rechace el
/// enlace del modelo sino el validador, con el error en <c>motivo</c>.
/// </summary>
public sealed record CancelacionPeticion(string? Motivo, string? Detalle)
{
    /// <summary>
    /// Ausente o vacío → <c>null</c> («Elige el motivo»); un nombre exacto del enum → ese motivo; cualquier otro texto
    /// (otra capitalización, números) → un valor fuera del enum que el validador rechaza («no es válido»).
    /// </summary>
    public MotivoCancelacion? MotivoComoEnum()
    {
        if (string.IsNullOrEmpty(Motivo))
        {
            return null;
        }

        return Enum.GetNames<MotivoCancelacion>().Contains(Motivo, StringComparer.Ordinal)
            ? Enum.Parse<MotivoCancelacion>(Motivo)
            : (MotivoCancelacion)(-1);
    }
}

/// <summary>
/// Cuerpo de la reimpresión (030/RF-01, RF-04). <c>Estacion</c> es <c>"Mostrador"</c> o <c>"Cocina"</c>; se recibe como
/// texto para que un valor desconocido lo rechace el validador, con el error en <c>estacion</c>.
/// </summary>
public sealed record ReimpresionPeticion(string? Estacion)
{
    /// <summary>
    /// Ausente o vacío → <c>null</c> («Elige la estación»); <c>"Mostrador"</c> o <c>"Cocina"</c> exactos → esa estación;
    /// cualquier otro texto → un valor fuera del enum que el validador rechaza.
    /// </summary>
    public EstacionImpresion? EstacionComoEnum() => Estacion switch
    {
        null or "" => null,
        nameof(EstacionImpresion.Mostrador) => EstacionImpresion.Mostrador,
        nameof(EstacionImpresion.Cocina) => EstacionImpresion.Cocina,
        _ => (EstacionImpresion)(-1),
    };
}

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

    /// <summary>
    /// Caja cancela un pedido Nuevo o En preparación con un motivo y avisa al cliente por WhatsApp; conserva el pago
    /// (018/RF-04 a RF-08, RF-10, RF-11).
    /// </summary>
    [HttpPost("pedidos/{id:guid}/cancelacion")]
    [RequiereRol(Rol.AdministradorGeneral, Rol.AdministradorSucursal, Rol.Cajero)]
    [ProducesResponseType<CancelacionPedidoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")] // Motivo inválido o estado no cancelable
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")] // El pedido cambió
    public async Task<ActionResult<CancelacionPedidoDto>> Cancelacion(
        Guid id, CancelacionPeticion peticion, CancellationToken ct) =>
        Ok(await mediador.Send(new CancelarPedidoCajaCommand(id, peticion.MotivoComoEnum(), peticion.Detalle), ct));

    /// <summary>
    /// Pide otra copia del ticket de un pedido para una estación; el cocinero sólo la de Cocina (030/RF-01 a RF-07,
    /// RF-15, RF-16).
    /// </summary>
    [HttpPost("pedidos/{id:guid}/reimpresion")]
    [RequiereRol(Rol.AdministradorGeneral, Rol.AdministradorSucursal, Rol.Cajero, Rol.Cocinero)]
    [ProducesResponseType<ReimpresionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")] // Estación inválida o pedido no reimprimible
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")] // Sin impresora, fallido o esperando
    public async Task<ActionResult<ReimpresionDto>> Reimpresion(
        Guid id, ReimpresionPeticion peticion, CancellationToken ct) =>
        Ok(await mediador.Send(new ReimprimirTicketCommand(id, peticion.EstacionComoEnum()), ct));
}
