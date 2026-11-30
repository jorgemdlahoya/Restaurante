using FluentValidation;

namespace Restaurante.Application.Features.Disponibilidad.CambiarDisponibilidadPlatillo;

public sealed class CambiarDisponibilidadPlatilloValidator : AbstractValidator<CambiarDisponibilidadPlatilloCommand>
{
    public CambiarDisponibilidadPlatilloValidator()
    {
        RuleFor(x => x.Agotado).NotNull().WithMessage(MensajesDisponibilidad.EstadoObligatorio);
    }
}
