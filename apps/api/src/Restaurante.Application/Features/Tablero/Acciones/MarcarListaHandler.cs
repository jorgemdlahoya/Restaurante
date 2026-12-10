using MediatR;

namespace Restaurante.Application.Features.Tablero.Acciones;

public sealed class MarcarListaHandler(AccionTablero accion) : IRequestHandler<MarcarListaCommand, AccionTableroDto>
{
    public Task<AccionTableroDto> Handle(MarcarListaCommand request, CancellationToken cancellationToken) =>
        accion.EjecutarAsync(request.PedidoId, p => p.MarcarLista(), cancellationToken);
}
