using FluentValidation;

namespace Restaurante.Application.Features.Disponibilidad.CambiarDisponibilidadVariante;

public sealed class CambiarDisponibilidadVarianteValidator : AbstractValidator<CambiarDisponibilidadVarianteCommand>
{
    public CambiarDisponibilidadVarianteValidator()
    {
        RuleFor(x => x.Agotada).NotNull().WithMessage(MensajesDisponibilidad.EstadoObligatorio);
    }
}
