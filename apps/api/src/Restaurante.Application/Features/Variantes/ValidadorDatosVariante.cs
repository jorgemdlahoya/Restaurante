using System.Text.RegularExpressions;
using FluentValidation;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.Variantes;

/// <summary>Reglas de formato de los datos de una variante (007/RF-03), compartidas por el alta y la edición.</summary>
public sealed class ValidadorDatosVariante : AbstractValidator<DatosVarianteDto>
{
    private static readonly Regex ExpresionSku = new(Variante.PatronSku, RegexOptions.CultureInvariant);

    public ValidadorDatosVariante()
    {
        RuleFor(x => x.Nombre)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("El nombre es obligatorio")
            .Must(n => string.IsNullOrWhiteSpace(n) || n.Trim().Length <= Variante.LongitudMaximaNombre)
            .WithMessage($"El nombre no puede superar {Variante.LongitudMaximaNombre} caracteres");

        // Las reglas viven en PrecioVariante (una sola fuente); aquí sólo se traducen a fallos de "precio".
        RuleFor(x => x.Precio).Custom((precio, contexto) =>
        {
            foreach (var error in PrecioVariante.Errores(precio))
            {
                contexto.AddFailure(error);
            }
        });

        RuleFor(x => x.Sku)
            .Must(s => string.IsNullOrWhiteSpace(s) || ExpresionSku.IsMatch(s.Trim()))
            .WithMessage("El SKU sólo admite letras, números, guiones y guion bajo (hasta 40)");
    }
}
