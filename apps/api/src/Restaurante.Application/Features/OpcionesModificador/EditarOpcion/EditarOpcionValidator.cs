using FluentValidation;

namespace Restaurante.Application.Features.OpcionesModificador.EditarOpcion;

public sealed class EditarOpcionValidator : AbstractValidator<EditarOpcionCommand>
{
    public EditarOpcionValidator()
    {
        // Los datos se validan sin prefijo ("nombre", no "datos.nombre"): el cuerpo de la API es plano.
        RuleFor(x => x.Datos)
            .SetValidator(new ValidadorDatosOpcion())
            .OverridePropertyName(string.Empty);
    }
}
