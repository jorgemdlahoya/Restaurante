using FluentValidation;

namespace Restaurante.Application.Features.OpcionesModificador.CrearOpcion;

public sealed class CrearOpcionValidator : AbstractValidator<CrearOpcionCommand>
{
    public CrearOpcionValidator()
    {
        // Los datos se validan sin prefijo ("nombre", no "datos.nombre"): el cuerpo de la API es plano.
        RuleFor(x => x.Datos)
            .SetValidator(new ValidadorDatosOpcion())
            .OverridePropertyName(string.Empty);
    }
}
