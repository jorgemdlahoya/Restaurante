using FluentValidation;

namespace Restaurante.Application.Features.Variantes.CambiarEstadoVariante;

public sealed class CambiarEstadoVarianteValidator : AbstractValidator<CambiarEstadoVarianteCommand>
{
    public CambiarEstadoVarianteValidator()
    {
        RuleFor(x => x.Activa).NotNull().WithMessage("El estado es obligatorio");
    }
}
