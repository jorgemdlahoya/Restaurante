using System.Text.RegularExpressions;

namespace Restaurante.Infrastructure.WhatsApp;

/// <summary>
/// Limpia los parámetros de texto de una plantilla antes de enviarlos a Meta, que rechaza saltos de línea, tabuladores
/// y más de 4 espacios seguidos (031/RF-04).
/// </summary>
public static partial class LimpiadorParametrosPlantilla
{
    /// <summary>Sustituye cualquier secuencia de espacios en blanco por un solo espacio y recorta los extremos.</summary>
    public static string Limpiar(string texto) => EspaciosEnBlanco().Replace(texto, " ").Trim();

    /// <summary>
    /// Limpia el texto y además quita los puntos finales del motivo («Se fue la luz.» → «Se fue la luz»). Un motivo sin
    /// nada más que puntos queda como «Sin detalle», porque Meta rechaza un parámetro vacío.
    /// </summary>
    public static string LimpiarMotivo(string motivo)
    {
        // Tras Limpiar el único espacio en blanco posible es ' ', así que basta recortar puntos y espacios.
        var limpio = Limpiar(motivo).TrimEnd('.', ' ');
        return limpio.Length == 0 ? "Sin detalle" : limpio;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex EspaciosEnBlanco();
}
