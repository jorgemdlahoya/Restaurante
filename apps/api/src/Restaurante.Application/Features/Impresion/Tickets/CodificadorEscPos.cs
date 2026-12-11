using System.Text;

namespace Restaurante.Application.Features.Impresion.Tickets;

/// <summary>Codifica un <see cref="Ticket"/> en bytes ESC/POS con la página de códigos CP858.</summary>
public static class CodificadorEscPos
{
    private const int PaginaCp858 = 858;
    private const byte Esc = 0x1B;
    private const byte Gs = 0x1D;
    private const byte SaltoLinea = 0x0A;
    private const byte Reemplazo = 0x3F; // '?'

    private static readonly Encoding Cp858;

    static CodificadorEscPos()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Cp858 = Encoding.GetEncoding(
            PaginaCp858, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    }

    public static byte[] Codificar(Ticket ticket)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        var salida = new List<byte> { Esc, 0x40, Esc, 0x74, 0x13 };

        foreach (var renglon in ticket.Renglones)
        {
            var normal = renglon.Alineacion == AlineacionRenglon.Izquierda && renglon.Estilo == EstiloRenglon.Normal;
            if (!normal)
            {
                salida.AddRange([Esc, 0x61, (byte)(renglon.Alineacion == AlineacionRenglon.Centro ? 1 : 0)]);
                salida.AddRange([Gs, 0x21, (byte)(renglon.Estilo == EstiloRenglon.DobleTamano ? 0x11 : 0x00)]);
            }

            salida.AddRange(CodificarTexto(renglon.Texto));
            salida.Add(SaltoLinea);

            if (!normal)
            {
                salida.AddRange([Esc, 0x61, 0x00]);
                salida.AddRange([Gs, 0x21, 0x00]);
            }
        }

        salida.AddRange([Gs, 0x56, 0x42, 0x03]);
        return [.. salida];
    }

    /// <summary>NFC y por <see cref="Rune"/>: un solo '?' por cada carácter que CP858 no representa.</summary>
    private static byte[] CodificarTexto(string texto)
    {
        var bytes = new List<byte>();
        foreach (var rune in texto.Normalize(NormalizationForm.FormC).EnumerateRunes())
        {
            try
            {
                bytes.AddRange(Cp858.GetBytes(rune.ToString()));
            }
            catch (EncoderFallbackException)
            {
                bytes.Add(Reemplazo);
            }
        }

        return [.. bytes];
    }
}
