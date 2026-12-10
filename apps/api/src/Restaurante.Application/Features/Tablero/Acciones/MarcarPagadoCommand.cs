using MediatR;

namespace Restaurante.Application.Features.Tablero.Acciones;

/// <summary>Caja registra el cobro de un pedido; repetirlo no cambia la hora del primer cobro (017/RF-13).</summary>
public sealed record MarcarPagadoCommand(Guid PedidoId) : IRequest<AccionTableroDto>;
