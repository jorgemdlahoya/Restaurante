using System.Text.RegularExpressions;

namespace Restaurante.Domain.Pedidos;

/// <summary>Única fuente de las reglas del nombre del cliente de un pedido web (015/RF-02).</summary>
public static partial class NombreCliente
{
    public const int LongitudMinima = 3;
    public const int LongitudMaxima = 80;

    [GeneratedRegex(@"^[\p{L}][\p{L}\s'’-]*$")]
    private static partial Regex Permitido();

    /// <summary>Mensajes de error; vacía si el nombre es válido. Un nulo cuenta como vacío.</summary>
    public static IReadOnlyList<string> Errores(string? nombre)
    {
        var errores = new List<string>();
        var texto = nombre?.Trim() ?? string.Empty;

        if (texto.Length < LongitudMinima)
        {
            errores.Add($"El nombre debe tener al menos {LongitudMinima} caracteres");
        }
        else if (texto.Length > LongitudMaxima)
        {
            errores.Add($"El nombre no puede superar {LongitudMaxima} caracteres");
        }
        else if (!Permitido().IsMatch(texto))
        {
            errores.Add("El nombre sólo puede tener letras, espacios, apóstrofo y guion");
        }

        return errores;
    }

    /// <summary>Recorta el nombre; lanza si <see cref="Errores"/> no está vacía.</summary>
    public static string Normalizar(string nombre)
    {
        var errores = Errores(nombre);
        if (errores.Count > 0)
        {
            throw new ArgumentException(string.Join("; ", errores), nameof(nombre));
        }

        return nombre.Trim();
    }
}
