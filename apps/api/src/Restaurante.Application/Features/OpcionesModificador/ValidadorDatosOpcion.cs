using FluentValidation;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.OpcionesModificador;

/// <summary>Reglas de formato de los datos de una opción (011/RF-02), compartidas por el alta y la edición.</summary>
public sealed class ValidadorDatosOpcion : AbstractValidator<DatosOpcionDto>
{
    public ValidadorDatosOpcion()
    {
        RuleFor(x => x.Nombre)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("El nombre es obligatorio")
            .Must(n => string.IsNullOrWhiteSpace(n) || n.Trim().Length <= OpcionModificador.LongitudMaximaNombre)
            .WithMessage($"El nombre no puede superar {OpcionModificador.LongitudMaximaNombre} caracteres");

        // La regla del costo vive en PrecioExtra (una sola fuente); aquí sólo se traduce a fallos de "precioExtra".
        RuleFor(x => x.PrecioExtra).Custom((precio, contexto) =>
        {
            foreach (var mensaje in PrecioExtra.Errores(precio))
            {
                contexto.AddFailure(mensaje);
            }
        });

        RuleFor(x => x.Orden)
            .Must(o => o is not null).WithMessage("El orden es obligatorio")
            .Must(o => o is null || o >= 1).WithMessage("El orden debe ser un entero mayor o igual que 1");
    }
}
