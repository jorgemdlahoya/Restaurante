using FluentValidation;
using MediatR;

namespace Restaurante.Application.Features.Tablero.Acciones;

/// <summary>Cocina marca Lista para entregar un pedido En preparación; no escribe al cliente (017/RF-07).</summary>
public sealed record MarcarListaCommand(Guid PedidoId) : IRequest<AccionTableroDto>;

public sealed class ValidadorMarcarLista : AbstractValidator<MarcarListaCommand>
{
    public ValidadorMarcarLista() => RuleFor(x => x.PedidoId).NotEmpty();
}

public sealed class MarcarListaHandler(AccionTablero accion) : IRequestHandler<MarcarListaCommand, AccionTableroDto>
{
    public Task<AccionTableroDto> Handle(MarcarListaCommand request, CancellationToken cancellationToken) =>
        accion.EjecutarAsync(request.PedidoId, p => p.MarcarLista(), cancellationToken);
}
