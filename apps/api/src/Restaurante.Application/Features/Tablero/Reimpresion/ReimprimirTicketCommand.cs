using MediatR;
using Restaurante.Domain.Impresion;

namespace Restaurante.Application.Features.Tablero.Reimpresion;

/// <summary>Pide otra copia del ticket de un pedido del tablero para una estación: Mostrador o Cocina (030/RF-01).</summary>
public sealed record ReimprimirTicketCommand(Guid PedidoId, EstacionImpresion? Estacion) : IRequest<ReimpresionDto>;
