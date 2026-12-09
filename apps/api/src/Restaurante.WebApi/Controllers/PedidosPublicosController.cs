using System.Text.Json.Serialization;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Restaurante.Application.Features.Pedidos.ConfirmarPedidoWeb;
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

/// <summary>
/// Respuesta del registro (015/RF-01, 016/RF-01..RF-04): <c>codigoPrueba</c> sólo aparece en el JSON con el modo de
/// pruebas encendido; si es nulo se omite.
/// </summary>
public sealed record PedidoRegistradoRespuesta(
    Guid Id,
    int Numero,
    string Estado,
    decimal Total,
    bool CodigoEnviado,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CodigoPrueba)
{
    public static PedidoRegistradoRespuesta De(PedidoRegistradoDto p) =>
        new(p.Id, p.Numero, p.Estado, p.Total, p.CodigoEnviado, p.CodigoPrueba);
}

/// <summary>Cuerpo de la confirmación (016/RF-05): el código de 4 dígitos como texto; su forma la valida FluentValidation.</summary>
public sealed record ConfirmacionPeticion(string? Codigo);

/// <summary>Respuesta de la confirmación (016/RF-05).</summary>
public sealed record PedidoConfirmadoRespuesta(int Numero, string Estado)
{
    public static PedidoConfirmadoRespuesta De(PedidoConfirmadoDto p) => new(p.Numero, p.Estado);
}

/// <summary>Registro y confirmación del pedido web de una sucursal (sin token); los middlewares fijan restaurante y sucursal desde la ruta.</summary>
[ApiController]
[Route("api/r/{slug}/s/{sucursal}")]
public sealed class PedidosPublicosController(IMediator mediador) : ControllerBase
{
    [HttpPost("pedidos")]
    [EndpointAnonimo]
    [ProducesResponseType<PedidoRegistradoRespuesta>(StatusCodes.Status201Created)]
    [ProducesResponseType<PedidoRegistradoRespuesta>(StatusCodes.Status200OK)] // La clave de idempotencia ya registró el pedido
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")] // Restaurante o sucursal no disponible
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")] // Cambió el pedido, cerrado o sin aviso
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")] // Demasiados códigos para el teléfono
    public async Task<ActionResult<PedidoRegistradoRespuesta>> Registrar(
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
        var respuesta = PedidoRegistradoRespuesta.De(resultado.Pedido);
        return resultado.Creado
            ? StatusCode(StatusCodes.Status201Created, respuesta)
            : Ok(respuesta);
    }

    /// <summary>
    /// Confirma el pedido con el código recibido por WhatsApp (016/HU-02). Un pedido de otra sucursal u otro
    /// restaurante responde 404 igual que uno inexistente (016/RF-14).
    /// </summary>
    [HttpPost("pedidos/{id:guid}/confirmacion")]
    [EndpointAnonimo]
    [ProducesResponseType<PedidoConfirmadoRespuesta>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")] // Formato o código incorrecto (intentosRestantes)
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")] // Pedido no encontrado
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")] // Código vencido o agotado, pedido expirado
    public async Task<ActionResult<PedidoConfirmadoRespuesta>> Confirmar(
        string slug, string sucursal, Guid id, ConfirmacionPeticion peticion, CancellationToken ct)
    {
        var confirmado = await mediador.Send(new ConfirmarPedidoWebCommand(id, peticion.Codigo), ct);
        return Ok(PedidoConfirmadoRespuesta.De(confirmado));
    }
}
