using FluentValidation;
using MediatR;

namespace Restaurante.Application.Features.Tablero.Acciones;

/// <summary>Caja entrega un pedido Lista para entregar ya pagado (017/RF-14, RF-15).</summary>
public sealed record EntregarPedidoCommand(Guid PedidoId) : IRequest<AccionTableroDto>;

public sealed class ValidadorEntregarPedido : AbstractValidator<EntregarPedidoCommand>
{
    public ValidadorEntregarPedido() => RuleFor(x => x.PedidoId).NotEmpty();
}

public sealed class EntregarPedidoHandler(AccionTablero accion)
    : IRequestHandler<EntregarPedidoCommand, AccionTableroDto>
{
    public Task<AccionTableroDto> Handle(EntregarPedidoCommand request, CancellationToken cancellationToken) =>
        accion.EjecutarAsync(request.PedidoId, p => p.Entregar(), cancellationToken);
}
