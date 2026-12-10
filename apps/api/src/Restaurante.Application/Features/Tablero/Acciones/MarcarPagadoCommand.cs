using FluentValidation;
using MediatR;

namespace Restaurante.Application.Features.Tablero.Acciones;

/// <summary>Caja registra el cobro de un pedido; repetirlo no cambia la hora del primer cobro (017/RF-13).</summary>
public sealed record MarcarPagadoCommand(Guid PedidoId) : IRequest<AccionTableroDto>;

public sealed class ValidadorMarcarPagado : AbstractValidator<MarcarPagadoCommand>
{
    public ValidadorMarcarPagado() => RuleFor(x => x.PedidoId).NotEmpty();
}

public sealed class MarcarPagadoHandler(AccionTablero accion, TimeProvider tiempo)
    : IRequestHandler<MarcarPagadoCommand, AccionTableroDto>
{
    public Task<AccionTableroDto> Handle(MarcarPagadoCommand request, CancellationToken cancellationToken) =>
        accion.EjecutarAsync(request.PedidoId, p => p.MarcarPagado(tiempo.GetUtcNow()), cancellationToken);
}
