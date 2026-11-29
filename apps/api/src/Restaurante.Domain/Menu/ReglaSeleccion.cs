namespace Restaurante.Domain.Menu;

/// <summary>Única fuente de la regla de selección (mínimo y máximo) de un grupo de modificadores (009/RF-02).</summary>
public static class ReglaSeleccion
{
    public const int Tope = 10;

    /// <summary>
    /// Errores por campo ("minimo", "maximo"); vacío si la regla es válida. «El mínimo no puede ser mayor que el
    /// máximo» sólo se informa si los dos valores están en rango.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Errores(int? minimo, int? maximo)
    {
        var errores = new Dictionary<string, IReadOnlyList<string>>();
        var minimoEnRango = false;
        var maximoEnRango = false;

        if (minimo is not { } min)
        {
            errores["minimo"] = ["El mínimo es obligatorio"];
        }
        else if (min < 0 || min > Tope)
        {
            errores["minimo"] = [$"El mínimo debe estar entre 0 y {Tope}"];
        }
        else
        {
            minimoEnRango = true;
        }

        if (maximo is not { } max)
        {
            errores["maximo"] = ["El máximo es obligatorio"];
        }
        else if (max < 1 || max > Tope)
        {
            errores["maximo"] = [$"El máximo debe estar entre 1 y {Tope}"];
        }
        else
        {
            maximoEnRango = true;
        }

        if (minimoEnRango && maximoEnRango && minimo > maximo)
        {
            errores["minimo"] = ["El mínimo no puede ser mayor que el máximo"];
        }

        return errores;
    }
}
