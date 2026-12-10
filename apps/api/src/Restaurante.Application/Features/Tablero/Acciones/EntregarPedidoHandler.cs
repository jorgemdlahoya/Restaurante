using MediatR;

namespace Restaurante.Application.Features.Tablero.Acciones;

public sealed class EntregarPedidoHandler(AccionTablero accion)
    : IRequestHandler<EntregarPedidoCommand, AccionTableroDto>
{
    public Task<AccionTableroDto> Handle(EntregarPedidoCommand request, CancellationToken cancellationToken) =>
        accion.EjecutarAsync(request.PedidoId, p => p.Entregar(), cancellationToken);
}
