using FluentValidation;

namespace Restaurante.Application.Features.Tablero.Acciones;

public sealed class ValidadorMarcarPagado : AbstractValidator<MarcarPagadoCommand>
{
    public ValidadorMarcarPagado() => RuleFor(x => x.PedidoId).NotEmpty();
}
