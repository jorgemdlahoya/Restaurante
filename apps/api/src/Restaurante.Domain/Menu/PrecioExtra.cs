namespace Restaurante.Domain.Menu;

/// <summary>Única fuente de las reglas del costo extra de una opción de modificador (011/RF-02).</summary>
public static class PrecioExtra
{
    public const decimal Maximo = PrecioVariante.Maximo;

    /// <summary>Mensajes de error; vacía si el costo es válido. Un nulo sólo produce «obligatorio».</summary>
    public static IReadOnlyList<string> Errores(decimal? precio)
    {
        if (precio is not { } p)
        {
            return ["El costo extra es obligatorio"];
        }

        var errores = new List<string>();
        if (p < 0)
        {
            errores.Add("El costo extra no puede ser negativo");
        }
        else if (p > Maximo)
        {
            errores.Add("El costo extra no puede superar 99,999.99");
        }
        else if (decimal.Round(p, 2) != p)
        {
            errores.Add("El costo extra debe tener como máximo 2 decimales");
        }

        return errores;
    }
}
