namespace Restaurante.Application.Features.Impresion.Tickets;

/// <summary>Utilidades puras de maquetado por columnas: salto de línea por palabras y renglón con precio.</summary>
public static class MaquetadorColumnas
{
    private const int Sangria = 2;

    /// <summary>
    /// Envuelve el texto en renglones de como máximo <paramref name="columnas"/> caracteres: el primero sin sangría y
    /// las continuaciones con 2 espacios. Corta entre palabras; una palabra sólo se parte si ella sola no cabe.
    /// </summary>
    public static IReadOnlyList<string> Envolver(string texto, int columnas)
    {
        ArgumentNullException.ThrowIfNull(texto);
        ArgumentOutOfRangeException.ThrowIfLessThan(columnas, Sangria + 1);

        var renglones = new List<string>();
        var actual = string.Empty;

        int Disponible() => columnas - (renglones.Count == 0 ? 0 : Sangria);

        void Cerrar()
        {
            renglones.Add((renglones.Count == 0 ? string.Empty : new string(' ', Sangria)) + actual);
            actual = string.Empty;
        }

        foreach (var palabra in texto.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (actual.Length > 0 && actual.Length + 1 + palabra.Length <= Disponible())
            {
                actual += " " + palabra;
                continue;
            }

            if (actual.Length > 0)
                Cerrar();

            var resto = palabra;
            while (resto.Length > Disponible())
            {
                var corte = Disponible();
                // No partir un par sustituto (emoji): se retrocede un carácter, o se incluye entero si no cabría otro.
                if (char.IsLowSurrogate(resto[corte]) && char.IsHighSurrogate(resto[corte - 1]))
                    corte = corte > 1 ? corte - 1 : corte + 1;

                actual = resto[..corte];
                resto = resto[corte..];
                Cerrar();
            }

            actual = resto;
        }

        if (actual.Length > 0 || renglones.Count == 0)
            Cerrar();

        return renglones;
    }

    /// <summary>
    /// Envuelve el texto en <c>columnas − anchoPrecio − 1</c> y alinea el precio a la derecha, sólo en el primer
    /// renglón.
    /// </summary>
    public static IReadOnlyList<string> ConPrecio(string texto, string precio, int columnas, int anchoPrecio)
    {
        ArgumentNullException.ThrowIfNull(precio);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(precio.Length, anchoPrecio);

        var anchoTexto = columnas - anchoPrecio - 1;
        var renglones = Envolver(texto, anchoTexto).ToList();
        renglones[0] = renglones[0].PadRight(anchoTexto) + " " + precio.PadLeft(anchoPrecio);
        return renglones;
    }
}
