using MediatR;

namespace Restaurante.Application.Features.Tablero.Cancelacion;

/// <summary>
/// Caja cancela un pedido Nuevo o En preparación con un motivo; <paramref name="Detalle"/> sólo cuenta con
/// <see cref="MotivoCancelacion.Otro"/> (018/RF-04, RF-06).
/// </summary>
public sealed record CancelarPedidoCajaCommand(Guid PedidoId, MotivoCancelacion? Motivo, string? Detalle)
    : IRequest<CancelacionPedidoDto>;
