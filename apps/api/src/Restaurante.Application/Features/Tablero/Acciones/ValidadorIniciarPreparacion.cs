using FluentValidation;

namespace Restaurante.Application.Features.Tablero.Acciones;

public sealed class ValidadorIniciarPreparacion : AbstractValidator<IniciarPreparacionCommand>
{
    public ValidadorIniciarPreparacion() => RuleFor(x => x.PedidoId).NotEmpty();
}
