using FluentValidation;

namespace Restaurante.Application.Features.Variantes.EditarVariante;

public sealed class EditarVarianteValidator : AbstractValidator<EditarVarianteCommand>
{
    public EditarVarianteValidator()
    {
        // Los datos se validan sin prefijo ("nombre", no "datos.nombre"): el cuerpo de la API es plano.
        RuleFor(x => x.Datos)
            .SetValidator(new ValidadorDatosVariante())
            .OverridePropertyName(string.Empty);
    }
}
