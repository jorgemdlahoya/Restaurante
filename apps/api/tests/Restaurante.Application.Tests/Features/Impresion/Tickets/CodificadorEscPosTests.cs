using Restaurante.Application.Features.Impresion.Tickets;

namespace Restaurante.Application.Tests.Features.Impresion.Tickets;

/// <summary>Modelo de ticket y codificación ESC/POS en CP858 (022/RF-03, RF-04).</summary>
public class CodificadorEscPosTests
{
    private static Ticket Un(params RenglonTicket[] renglones) => new(32, renglones);

    private static byte[] Cuerpo(byte[] bytes) => bytes[5..^4];

    [Fact(DisplayName = "022/RF-03: el ticket empieza con 1B 40 1B 74 13 y termina con 1D 56 42 03")]
    public void Prefijo_y_sufijo()
    {
        var bytes = CodificadorEscPos.Codificar(Un(new RenglonTicket("HOLA")));

        Assert.Equal(new byte[] { 0x1B, 0x40, 0x1B, 0x74, 0x13 }, bytes[..5]);
        Assert.Equal(new byte[] { 0x1D, 0x56, 0x42, 0x03 }, bytes[^4..]);
    }

    [Fact(DisplayName = "022/RF-03: un renglón centrado en doble tamaño se emite como 1B 61 01 1D 21 11 <texto> 0A y luego vuelve a 1B 61 00 1D 21 00")]
    public void Renglon_centrado_doble_tamano()
    {
        var bytes = CodificadorEscPos.Codificar(
            Un(new RenglonTicket("AB", AlineacionRenglon.Centro, EstiloRenglon.DobleTamano)));

        var esperado = new byte[]
        {
            0x1B, 0x61, 0x01, 0x1D, 0x21, 0x11, 0x41, 0x42, 0x0A, 0x1B, 0x61, 0x00, 0x1D, 0x21, 0x00,
        };
        Assert.Equal(esperado, Cuerpo(bytes));
    }

    [Fact(DisplayName = "022/RF-04: Ñ, á, ü, ¿ y ¡ se codifican como A5, A0, 81, A8 y AD")]
    public void Acentos_en_cp858()
    {
        var bytes = CodificadorEscPos.Codificar(Un(new RenglonTicket("Ñáü¿¡")));

        Assert.Equal(new byte[] { 0xA5, 0xA0, 0x81, 0xA8, 0xAD, 0x0A }, Cuerpo(bytes));
    }

    [Fact(DisplayName = "022/RF-04: un emoji se codifica como un solo 3F")]
    public void Emoji_un_solo_signo()
    {
        var bytes = CodificadorEscPos.Codificar(Un(new RenglonTicket("A😀B")));

        Assert.Equal(new byte[] { 0x41, 0x3F, 0x42, 0x0A }, Cuerpo(bytes));
    }

    [Fact(DisplayName = "022/RF-04: una vocal con acento combinado (NFD) se codifica igual que la precompuesta")]
    public void Nfd_igual_que_nfc()
    {
        var nfd = CodificadorEscPos.Codificar(Un(new RenglonTicket("Lo\u0301pez")));
        var nfc = CodificadorEscPos.Codificar(Un(new RenglonTicket("López")));

        Assert.Equal(nfc, nfd);
        Assert.Contains((byte)0xA2, nfd);
    }

    [Fact(DisplayName = "022/RF-04: un sustituto suelto se codifica como 3F sin lanzar")]
    public void Sustituto_suelto()
    {
        var bytes = CodificadorEscPos.Codificar(Un(new RenglonTicket("A\uD83DB\uDE00C")));

        Assert.Equal(new byte[] { 0x41, 0x3F, 0x42, 0x3F, 0x43, 0x0A }, Cuerpo(bytes));
    }

    [Fact(DisplayName = "022/RF-04: los caracteres de control del texto no llegan a la impresora")]
    public void Controles_saneados()
    {
        var bytes = CodificadorEscPos.Codificar(Un(new RenglonTicket("A\nB\u001BC\u007FD\t")));

        Assert.Equal(new byte[] { 0x41, 0x20, 0x42, 0x20, 0x43, 0x20, 0x44, 0x20, 0x0A }, Cuerpo(bytes));
    }

    [Fact(DisplayName = "022/RF-03: ComoTexto centra con espacios a la izquierda y no deja espacios finales")]
    public void Como_texto()
    {
        var ticket = new Ticket(32,
        [
            new RenglonTicket("SUCURSAL CENTRO", AlineacionRenglon.Centro),
            new RenglonTicket("ORDEN #12", AlineacionRenglon.Centro, EstiloRenglon.DobleTamano),
            new RenglonTicket("Cliente: Ana   "),
        ]);

        Assert.Equal("        SUCURSAL CENTRO\n   ORDEN #12\nCliente: Ana", ticket.ComoTexto());
    }
}
