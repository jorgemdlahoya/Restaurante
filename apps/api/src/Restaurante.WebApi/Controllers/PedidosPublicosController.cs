using System.Text.Json.Serialization;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
using Restaurante.WebApi.Filtros;

namespace Restaurante.WebApi.Controllers;

/// <summary>Línea del cuerpo del pedido. Anulable para que lo faltante lo valide FluentValidation.</summary>
public sealed record LineaPeticion(
    Guid? VarianteId,
    IReadOnlyList<Guid>? OpcionIds,
    // MVC lee JSON con las opciones Web (un "2" entre comillas se aceptaría como número): sólo numérico.
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] int? Cantidad,
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] decimal? PrecioUnitario);

/// <summary>Cuerpo del pedido web (015). El total visto se recibe pero se ignora: el total lo calcula el servidor.</summary>
public sealed record PedidoPeticion(
    string? Nombre,
    string? Telefono,
    bool? Consentimiento,
    Guid? ClaveIdempotencia,
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] decimal? TotalVisto,
    IReadOnlyList<LineaPeticion>? Lineas);

/// <summary>Registro del pedido web de una sucursal (sin token); los middlewares fijan restaurante y sucursal desde la ruta.</summary>
[ApiController]
[Route("api/r/{slug}/s/{sucursal}")]
public sealed class PedidosPublicosController(IMediator mediador) : ControllerBase
{
    [HttpPost("pedidos")]
    [EndpointAnonimo]
    [ProducesResponseType<PedidoRegistradoDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<PedidoRegistradoDto>(StatusCodes.Status200OK)] // La clave de idempotencia ya registró el pedido
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")] // Restaurante o sucursal no disponible
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")] // Cambió el pedido, cerrado o sin aviso
    public async Task<ActionResult<PedidoRegistradoDto>> Registrar(
        string slug, string sucursal, PedidoPeticion peticion, CancellationToken ct)
    {
        var resultado = await mediador.Send(
            new RegistrarPedidoWebCommand(
                slug,
                peticion.Nombre,
                peticion.Telefono,
                peticion.Consentimiento,
                peticion.ClaveIdempotencia,
                peticion.TotalVisto,
                peticion.Lineas?
                    .Select(l => l is null ? null! : new LineaPedidoComando(l.VarianteId, l.OpcionIds, l.Cantidad, l.PrecioUnitario))
                    .ToList()),
            ct);

        // Sin cabecera Location: no hay consulta pública de un pedido.
        return resultado.Creado
            ? StatusCode(StatusCodes.Status201Created, resultado.Pedido)
            : Ok(resultado.Pedido);
    }
}
