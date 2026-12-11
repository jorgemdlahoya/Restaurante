using FluentValidation;
using Restaurante.Domain.Impresion;

namespace Restaurante.Application.Features.Impresoras;

/// <summary>Datos comunes del alta y la edición de una impresora.</summary>
public interface IDatosImpresora
{
    string Nombre { get; }
    int? Ancho { get; }
    IReadOnlyList<string> Estaciones { get; }
}

/// <summary>Reglas de formato (021/RF-03) compartidas por el alta y la edición; campos <c>nombre</c>, <c>ancho</c>, <c>estaciones</c>.</summary>
public abstract class ValidadorDatosImpresora<T> : AbstractValidator<T> where T : IDatosImpresora
{
    protected ValidadorDatosImpresora()
    {
        RuleFor(x => x.Nombre)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("El nombre es obligatorio")
            .Must(n => string.IsNullOrWhiteSpace(n) || n.Trim().Length <= DispositivoImpresion.LongitudMaximaNombre)
            .WithMessage($"El nombre no puede superar {DispositivoImpresion.LongitudMaximaNombre} caracteres")
            .OverridePropertyName("nombre");

        RuleFor(x => x.Ancho)
            .Must(a => a is null or 58 or 80).WithMessage("El ancho debe ser 58 u 80")
            .OverridePropertyName("ancho");

        RuleFor(x => x.Estaciones)
            .Must(e => e is { Count: > 0 }).WithMessage("Indica al menos una estación")
            .Must(e => e is null || e.All(s => ConversorEstaciones.TryParse(s, out _)))
            .WithMessage("Estación desconocida: usa Mostrador o Cocina")
            .OverridePropertyName("estaciones");
    }
}

internal static class ConversorEstaciones
{
    public static bool TryParse(string? nombre, out EstacionImpresion estacion)
    {
        estacion = (nombre?.Trim().ToLowerInvariant()) switch
        {
            "mostrador" => EstacionImpresion.Mostrador,
            "cocina" => EstacionImpresion.Cocina,
            _ => EstacionImpresion.Ninguna,
        };
        return estacion != EstacionImpresion.Ninguna;
    }

    public static EstacionImpresion Unir(IEnumerable<string> nombres)
    {
        var union = EstacionImpresion.Ninguna;
        foreach (var n in nombres)
        {
            TryParse(n, out var e);
            union |= e;
        }

        return union;
    }

    public static AnchoPapel Ancho(int? ancho) => ancho == 80 ? AnchoPapel.Mm80 : AnchoPapel.Mm58;
}
