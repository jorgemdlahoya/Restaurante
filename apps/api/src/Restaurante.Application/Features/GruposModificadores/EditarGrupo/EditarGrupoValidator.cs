using FluentValidation;

namespace Restaurante.Application.Features.GruposModificadores.EditarGrupo;

public sealed class EditarGrupoValidator : AbstractValidator<EditarGrupoCommand>
{
    public EditarGrupoValidator()
    {
        // Los datos se validan sin prefijo ("nombre", no "datos.nombre"): el cuerpo de la API es plano.
        RuleFor(x => x.Datos)
            .SetValidator(new ValidadorDatosGrupo())
            .OverridePropertyName(string.Empty);
    }
}
