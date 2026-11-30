using FluentValidation;

namespace Restaurante.Application.Features.GruposModificadores.VincularGrupoAVariante;

public sealed class VincularGrupoAVarianteValidator : AbstractValidator<VincularGrupoAVarianteCommand>
{
    public VincularGrupoAVarianteValidator()
    {
        RuleFor(x => x.GrupoId).ConGrupoObligatorio();
    }
}
