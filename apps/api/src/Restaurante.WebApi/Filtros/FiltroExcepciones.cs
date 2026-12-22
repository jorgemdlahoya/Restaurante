using System.Diagnostics;
using FluentValidation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
using Restaurante.Domain.Impresion;
using Restaurante.Domain.Pedidos;

namespace Restaurante.WebApi.Filtros;

/// <summary>Traduce las excepciones a <see cref="ProblemDetails"/>; nunca expone detalles internos.</summary>
public sealed class FiltroExcepciones(ILogger<FiltroExcepciones> logger) : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        context.Result = context.Exception switch
        {
            ValidationException validacion => Validacion(validacion),
            CodigoIncorrectoException e => Validacion(e),
            CredencialesInvalidasException e => Problema(StatusCodes.Status401Unauthorized, "No autenticado", e.Message),
            SucursalNoDisponibleException => Problema(
                StatusCodes.Status404NotFound,
                Seguridad.MiddlewareContextoSucursal.TituloNoDisponible,
                Seguridad.MiddlewareContextoSucursal.DetalleNoDisponible),
            NoEncontradoException e => Problema(StatusCodes.Status404NotFound, "No encontrado", e.Message),
            ProhibidoException e => Problema(StatusCodes.Status403Forbidden, "Acceso denegado", e.Message),
            SinSucursalesActivasException e => Problema(StatusCodes.Status403Forbidden, "Sin sucursales activas", e.Message),
            PedidoCambiadoException e => Conflicto(e),
            ConflictoCamposException e => Conflicto(e),
            CategoriaConPlatillosException e => Conflicto(e),
            UnicaVarianteException e => Problema(StatusCodes.Status409Conflict, "Conflicto", e.Message),
            TransicionInvalidaException e => Problema(StatusCodes.Status400BadRequest, "Solicitud inválida", e.Message),
            PedidoSinPagarException e => Problema(StatusCodes.Status400BadRequest, "Solicitud inválida", e.Message),
            PedidoNoCobrableException e => Problema(StatusCodes.Status400BadRequest, "Solicitud inválida", e.Message),
            ReimpresionNoPermitidaException e => Problema(StatusCodes.Status400BadRequest, "Solicitud inválida", e.Message),
            ConflictoException e => Problema(StatusCodes.Status409Conflict, "Conflicto", e.Message),
            TrabajoNoDisponibleException e => Problema(StatusCodes.Status409Conflict, "Conflicto", e.Message),
            PedidoCanceladoException e => Problema(StatusCodes.Status409Conflict, "Conflicto", e.Message),
            TrabajoNoReclamadoException e => Problema(StatusCodes.Status409Conflict, "Conflicto", e.Message),
            ReenviosAgotadosException e => Problema(StatusCodes.Status409Conflict, "Conflicto", e.Message),
            DemasiadasSolicitudesException e => Problema(
                StatusCodes.Status429TooManyRequests, "Demasiadas solicitudes", e.Message),
            _ => ErrorInterno(context),
        };
        context.ExceptionHandled = true;
    }

    private static ObjectResult Validacion(ValidationException excepcion) =>
        RespuestasProblema.Validacion(excepcion.Errors
            .GroupBy(e => e.PropertyName)
            .Select(g => KeyValuePair.Create(g.Key, g.Select(e => e.ErrorMessage).ToArray())));

    /// <summary>400 en <c>codigo</c> con la extensión <c>intentosRestantes</c> (016/RF-07); el intento ya se guardó.</summary>
    private static ObjectResult Validacion(CodigoIncorrectoException excepcion)
    {
        var resultado = RespuestasProblema.Validacion(
            [KeyValuePair.Create(CodigoIncorrectoException.Campo, new[] { excepcion.Message })]);
        ((ProblemDetails)resultado.Value!).Extensions["intentosRestantes"] = excepcion.IntentosRestantes;
        return resultado;
    }

    private static ObjectResult Conflicto(ConflictoCamposException excepcion)
    {
        var detalles = new ProblemDetails
        {
            Status = StatusCodes.Status409Conflict,
            Title = "Conflicto",
            Detail = excepcion.Message,
        };
        detalles.Extensions["errors"] = RespuestasProblema.ConClavesCamelCase(excepcion.Errores);
        return Resultado(detalles);
    }

    /// <summary>409 «El pedido cambió»: <c>cambios</c> (sin los campos de precio que no aplican) y el <c>total</c> vigente.</summary>
    private static ObjectResult Conflicto(PedidoCambiadoException excepcion)
    {
        var detalles = new ProblemDetails
        {
            Status = StatusCodes.Status409Conflict,
            Title = excepcion.Message,
        };
        detalles.Extensions["cambios"] = excepcion.Cambios.Select(c =>
        {
            var cambio = new Dictionary<string, object> { ["indice"] = c.Indice, ["tipo"] = c.Tipo };
            if (c.PrecioAnterior is { } anterior)
            {
                cambio["precioAnterior"] = anterior;
            }

            if (c.PrecioNuevo is { } nuevo)
            {
                cambio["precioNuevo"] = nuevo;
            }

            return cambio;
        }).ToList();
        detalles.Extensions["total"] = excepcion.Total;
        return Resultado(detalles);
    }

    private static ObjectResult Conflicto(CategoriaConPlatillosException excepcion)
    {
        var detalles = new ProblemDetails
        {
            Status = StatusCodes.Status409Conflict,
            Title = "Conflicto",
            Detail = excepcion.Message,
        };
        detalles.Extensions["platillos"] = excepcion.Cantidad;
        return Resultado(detalles);
    }

    private ObjectResult ErrorInterno(ExceptionContext context)
    {
        var traceId = Activity.Current?.Id ?? context.HttpContext.TraceIdentifier;
        logger.LogError(context.Exception, "Excepción no controlada. traceId={TraceId}", traceId);

        var detalles = new ProblemDetails
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = "Error interno",
            Detail = "Ocurrió un error inesperado. Indique el identificador de traza al soporte.",
        };
        detalles.Extensions["traceId"] = traceId;
        return Resultado(detalles);
    }

    private static ObjectResult Problema(int estado, string titulo, string detalle) =>
        Resultado(new ProblemDetails { Status = estado, Title = titulo, Detail = detalle });

    private static ObjectResult Resultado(ProblemDetails detalles) => RespuestasProblema.Resultado(detalles);
}
