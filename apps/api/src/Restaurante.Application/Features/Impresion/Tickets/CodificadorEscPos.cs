namespace Restaurante.Application.Features.Impresion.Tickets;

/// <summary>Codifica un <see cref="Ticket"/> en bytes ESC/POS con la página de códigos CP858.</summary>
public static class CodificadorEscPos
{
    private const byte Esc = 0x1B;
    private const byte Gs = 0x1D;
    private const byte SaltoLinea = 0x0A;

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

            salida.AddRange(TextoImprimible.Codificar(renglon.Texto));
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
}
