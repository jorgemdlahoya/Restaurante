using System.Text;

namespace Restaurante.Application.Features.Impresion.Tickets;

/// <summary>
/// Saneado del texto que llega al papel: tras <see cref="Sanear"/> cada <see cref="char"/> es un carácter de un byte en
/// CP858, así que <c>Length</c> es igual a las columnas impresas (022/RF-09).
/// </summary>
public static class TextoImprimible
{
    private const int PaginaCp858 = 858;
    private const char Reemplazo = '?';

    private static readonly Encoding Cp858 = CrearCp858();

    private static Encoding CrearCp858()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(PaginaCp858, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    }

    /// <summary>
    /// Sustitutos sueltos → '?', NFC, controles (&lt; 0x20 y 0x7F) → espacio y un solo '?' por cada <see cref="Rune"/>
    /// que CP858 no representa. Es idempotente.
    /// </summary>
    public static string Sanear(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);

        var sb = new StringBuilder(texto.Length);
        foreach (var rune in SinSustitutosSueltos(texto).Normalize(NormalizationForm.FormC).EnumerateRunes())
        {
            if (rune.Value < 0x20 || rune.Value == 0x7F)
                sb.Append(' ');
            else if (Representable(rune))
                sb.Append(rune.ToString());
            else
                sb.Append(Reemplazo);
        }

        return sb.ToString();
    }

    /// <summary>Bytes CP858 del texto saneado (un byte por carácter).</summary>
    public static byte[] Codificar(string texto) => Cp858.GetBytes(Sanear(texto));

    private static bool Representable(Rune rune)
    {
        try
        {
            Cp858.GetBytes(rune.ToString());
            return true;
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }

    private static string SinSustitutosSueltos(string texto)
    {
        var sb = new StringBuilder(texto.Length);
        for (var i = 0; i < texto.Length; i++)
        {
            if (char.IsHighSurrogate(texto[i]) && i + 1 < texto.Length && char.IsLowSurrogate(texto[i + 1]))
            {
                sb.Append(texto[i]).Append(texto[i + 1]);
                i++;
            }
            else
            {
                sb.Append(char.IsSurrogate(texto[i]) ? Reemplazo : texto[i]);
            }
        }

        return sb.ToString();
    }
}
