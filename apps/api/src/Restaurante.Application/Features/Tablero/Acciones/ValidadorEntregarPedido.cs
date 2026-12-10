using FluentValidation;

namespace Restaurante.Application.Features.Tablero.Acciones;

public sealed class ValidadorEntregarPedido : AbstractValidator<EntregarPedidoCommand>
{
    public ValidadorEntregarPedido() => RuleFor(x => x.PedidoId).NotEmpty();
}
