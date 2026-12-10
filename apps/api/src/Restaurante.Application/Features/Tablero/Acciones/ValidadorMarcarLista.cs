using FluentValidation;

namespace Restaurante.Application.Features.Tablero.Acciones;

public sealed class ValidadorMarcarLista : AbstractValidator<MarcarListaCommand>
{
    public ValidadorMarcarLista() => RuleFor(x => x.PedidoId).NotEmpty();
}
