using FluentValidation;
using MediatR;

namespace Restaurante.Application.Features.Tablero.Acciones;

/// <summary>Cocina inicia la preparación de un pedido Nuevo (017/RF-06).</summary>
public sealed record IniciarPreparacionCommand(Guid PedidoId) : IRequest<AccionTableroDto>;

public sealed class ValidadorIniciarPreparacion : AbstractValidator<IniciarPreparacionCommand>
{
    public ValidadorIniciarPreparacion() => RuleFor(x => x.PedidoId).NotEmpty();
}

public sealed class IniciarPreparacionHandler(AccionTablero accion)
    : IRequestHandler<IniciarPreparacionCommand, AccionTableroDto>
{
    public Task<AccionTableroDto> Handle(IniciarPreparacionCommand request, CancellationToken cancellationToken) =>
        accion.EjecutarAsync(request.PedidoId, p => p.IniciarPreparacion(), cancellationToken);
}
