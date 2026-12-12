using Restaurante.Domain.WhatsApp;

namespace Restaurante.Domain.Tests.WhatsApp;

public class MensajeEntranteWhatsAppTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    private static MensajeEntranteWhatsApp Nuevo() =>
        MensajeEntranteWhatsApp.Crear(
            Guid.NewGuid(), Guid.NewGuid(), "wamid.1", "+525512345678", Ahora,
            TipoMensajeEntrante.Texto, "hola", null, Ahora);

    [Fact(DisplayName = "023/RF-07: el tercer RegistrarFallo deja el mensaje Fallido; los dos primeros lo dejan Pendiente")]
    public void RegistrarFallo_TresIntentos()
    {
        var mensaje = Nuevo();
        Assert.Equal(EstadoMensajeEntrante.Pendiente, mensaje.Estado);

        mensaje.RegistrarFallo(Ahora);
        Assert.Equal(EstadoMensajeEntrante.Pendiente, mensaje.Estado);
        mensaje.RegistrarFallo(Ahora);
        Assert.Equal(EstadoMensajeEntrante.Pendiente, mensaje.Estado);
        Assert.Equal(2, mensaje.Intentos);

        mensaje.RegistrarFallo(Ahora);
        Assert.Equal(EstadoMensajeEntrante.Fallido, mensaje.Estado);
        Assert.Equal(MensajeEntranteWhatsApp.MaxIntentos, mensaje.Intentos);
    }

    [Fact(DisplayName = "023/RF-07: MarcarProcesado deja el mensaje Procesado con la fecha")]
    public void MarcarProcesado_RegistraFecha()
    {
        var mensaje = Nuevo();
        mensaje.MarcarProcesado(Ahora.AddSeconds(2));

        Assert.Equal(EstadoMensajeEntrante.Procesado, mensaje.Estado);
        Assert.Equal(Ahora.AddSeconds(2), mensaje.ProcesadoEn);
    }

    [Fact(DisplayName = "023/RF-06: crear un mensaje entrante con un teléfono no E.164 lanza ArgumentException")]
    public void Crear_TelefonoInvalido()
    {
        Assert.Throws<ArgumentException>(() => MensajeEntranteWhatsApp.Crear(
            Guid.NewGuid(), Guid.NewGuid(), "wamid.1", "5512345678", Ahora,
            TipoMensajeEntrante.Texto, "hola", null, Ahora));
    }

    [Fact(DisplayName = "023/RF-24: crear un mensaje del buzón con un teléfono no E.164 lanza ArgumentException")]
    public void Buzon_TelefonoInvalido()
    {
        Assert.Throws<ArgumentException>(() => MensajeBuzonWhatsApp.Crear(
            Guid.NewGuid(), Guid.NewGuid(), "5512345678", "text", "{}", Ahora));
    }

    [Fact(DisplayName = "023/RF-24: el mensaje del buzón sólo acepta los tipos text, list y button")]
    public void Buzon_TipoInvalido()
    {
        Assert.Throws<ArgumentException>(() => MensajeBuzonWhatsApp.Crear(
            Guid.NewGuid(), Guid.NewGuid(), "+525512345678", "image", "{}", Ahora));

        var mensaje = MensajeBuzonWhatsApp.Crear(
            Guid.NewGuid(), Guid.NewGuid(), "+525512345678", "list", "{}", Ahora);
        Assert.Equal("list", mensaje.Tipo);
    }

    [Fact(DisplayName = "023/RF-20: crear una baja de avisos con un teléfono no E.164 lanza ArgumentException")]
    public void Baja_TelefonoInvalido()
    {
        Assert.Throws<ArgumentException>(() => BajaAvisosWhatsApp.Crear(
            Guid.NewGuid(), Guid.NewGuid(), "123", Ahora));
        var baja = BajaAvisosWhatsApp.Crear(Guid.NewGuid(), Guid.NewGuid(), "+525512345678", Ahora);
        Assert.Equal(Ahora, baja.DadaDeBajaEn);
    }
}
