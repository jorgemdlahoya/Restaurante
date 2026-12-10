using MediatR;

namespace Restaurante.Application.Features.Tablero.Acciones;

/// <summary>Cocina marca Lista para entregar un pedido En preparación; no escribe al cliente (017/RF-07).</summary>
public sealed record MarcarListaCommand(Guid PedidoId) : IRequest<AccionTableroDto>;
