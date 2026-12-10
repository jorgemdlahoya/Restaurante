using MediatR;

namespace Restaurante.Application.Features.Tablero.Acciones;

public sealed class MarcarPagadoHandler(AccionTablero accion, TimeProvider tiempo)
    : IRequestHandler<MarcarPagadoCommand, AccionTableroDto>
{
    public Task<AccionTableroDto> Handle(MarcarPagadoCommand request, CancellationToken cancellationToken) =>
        accion.EjecutarAsync(request.PedidoId, p => p.MarcarPagado(tiempo.GetUtcNow()), cancellationToken);
}
