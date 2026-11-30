using FluentValidation;

namespace Restaurante.Application.Features.GruposModificadores.VincularGrupoAPlatillo;

public sealed class VincularGrupoAPlatilloValidator : AbstractValidator<VincularGrupoAPlatilloCommand>
{
    public VincularGrupoAPlatilloValidator()
    {
        RuleFor(x => x.GrupoId).ConGrupoObligatorio();
    }
}
