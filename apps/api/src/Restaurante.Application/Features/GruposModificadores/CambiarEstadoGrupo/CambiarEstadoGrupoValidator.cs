using FluentValidation;

namespace Restaurante.Application.Features.GruposModificadores.CambiarEstadoGrupo;

public sealed class CambiarEstadoGrupoValidator : AbstractValidator<CambiarEstadoGrupoCommand>
{
    public CambiarEstadoGrupoValidator()
    {
        RuleFor(x => x.Activo).NotNull().WithMessage("El estado es obligatorio");
    }
}
