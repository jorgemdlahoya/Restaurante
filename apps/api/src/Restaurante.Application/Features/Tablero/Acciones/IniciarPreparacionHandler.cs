using MediatR;

namespace Restaurante.Application.Features.Tablero.Acciones;

public sealed class IniciarPreparacionHandler(AccionTablero accion)
    : IRequestHandler<IniciarPreparacionCommand, AccionTableroDto>
{
    public Task<AccionTableroDto> Handle(IniciarPreparacionCommand request, CancellationToken cancellationToken) =>
        accion.EjecutarAsync(request.PedidoId, p => p.IniciarPreparacion(), cancellationToken);
}
