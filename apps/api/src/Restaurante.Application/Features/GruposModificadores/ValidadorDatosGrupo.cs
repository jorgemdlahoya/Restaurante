using FluentValidation;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.GruposModificadores;

/// <summary>Reglas de formato de los datos de un grupo (009/RF-02), compartidas por el alta y la edición.</summary>
public sealed class ValidadorDatosGrupo : AbstractValidator<DatosGrupoDto>
{
    public ValidadorDatosGrupo()
    {
        RuleFor(x => x.Nombre)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("El nombre es obligatorio")
            .Must(n => string.IsNullOrWhiteSpace(n) || n.Trim().Length <= GrupoModificadores.LongitudMaximaNombre)
            .WithMessage($"El nombre no puede superar {GrupoModificadores.LongitudMaximaNombre} caracteres");

        // La regla vive en ReglaSeleccion (una sola fuente); aquí sólo se traduce a fallos de "minimo" y "maximo".
        // Se evalúa siempre, para que el 400 traiga todos los campos con error a la vez.
        RuleFor(x => x).Custom((datos, contexto) =>
        {
            foreach (var (campo, mensajes) in ReglaSeleccion.Errores(datos.Minimo, datos.Maximo))
            {
                foreach (var mensaje in mensajes)
                {
                    contexto.AddFailure(campo, mensaje);
                }
            }
        });
    }
}
