using FluentValidation;

namespace Restaurante.Application.Features.OpcionesModificador.CambiarEstadoOpcion;

public sealed class CambiarEstadoOpcionValidator : AbstractValidator<CambiarEstadoOpcionCommand>
{
    public CambiarEstadoOpcionValidator()
    {
        RuleFor(x => x.Activa).NotNull().WithMessage("El estado es obligatorio");
    }
}
