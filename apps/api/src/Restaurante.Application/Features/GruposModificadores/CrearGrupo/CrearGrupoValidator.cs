using FluentValidation;

namespace Restaurante.Application.Features.GruposModificadores.CrearGrupo;

public sealed class CrearGrupoValidator : AbstractValidator<CrearGrupoCommand>
{
    public CrearGrupoValidator()
    {
        // Los datos se validan sin prefijo ("nombre", no "datos.nombre"): el cuerpo de la API es plano.
        RuleFor(x => x.Datos)
            .SetValidator(new ValidadorDatosGrupo())
            .OverridePropertyName(string.Empty);
    }
}
