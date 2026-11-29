using FluentValidation;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.Platillos.CrearPlatillo;

public sealed class CrearPlatilloValidator : AbstractValidator<CrearPlatilloCommand>
{
    public CrearPlatilloValidator()
    {
        // Los datos se validan sin prefijo ("nombre", no "datos.nombre"): el cuerpo de la API es plano.
        RuleFor(x => x.Datos)
            .SetValidator(new ValidadorDatosPlatillo())
            .OverridePropertyName(string.Empty);

        // Las reglas viven en PrecioVariante (una sola fuente); aquí sólo se traducen a fallos de "precio".
        RuleFor(x => x.Precio).Custom((precio, contexto) =>
        {
            foreach (var error in PrecioVariante.Errores(precio))
            {
                contexto.AddFailure(error);
            }
        });
    }
}
