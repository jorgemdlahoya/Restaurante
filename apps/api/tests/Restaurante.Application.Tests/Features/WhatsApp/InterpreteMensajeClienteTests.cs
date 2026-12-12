using Restaurante.Application.Features.WhatsApp.Bot;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Tests.Features.WhatsApp;

public class InterpreteMensajeClienteTests
{
    private static IntencionCliente Texto(string texto) =>
        InterpreteMensajeCliente.Interpretar(TipoMensajeEntrante.Texto, texto, null);

    [Theory(DisplayName = "023/RF-09: saludos son Saludo")]
    [InlineData("Hola")]
    [InlineData("buenas tardes")]
    [InlineData("¡Buenos días!")]
    public void Saludos(string texto) => Assert.IsType<IntencionCliente.Saludo>(Texto(texto));

    [Theory(DisplayName = "023/RF-09: menú e inicio son Menu")]
    [InlineData("Menú")]
    [InlineData("MENU!")]
    [InlineData("inicio")]
    public void Menu(string texto) => Assert.IsType<IntencionCliente.Menu>(Texto(texto));

    [Theory(DisplayName = "023/RF-20: baja es Baja")]
    [InlineData("BAJA")]
    [InlineData("Bája")]
    [InlineData(" baja. ")]
    public void Baja(string texto) => Assert.IsType<IntencionCliente.Baja>(Texto(texto));

    [Fact(DisplayName = "023/RF-13: \"quiero tacos\" es NoReconocido")]
    public void TextoLibre() => Assert.IsType<IntencionCliente.NoReconocido>(Texto("quiero tacos"));

    [Fact(DisplayName = "023/RF-13: una imagen (Otro) es NoReconocido")]
    public void Otro() =>
        Assert.IsType<IntencionCliente.NoReconocido>(InterpreteMensajeCliente.Interpretar(TipoMensajeEntrante.Otro, null, null));

    [Fact(DisplayName = "023/RF-13: un id de respuesta ilegible es NoReconocido")]
    public void IdIlegible() =>
        Assert.IsType<IntencionCliente.NoReconocido>(
            InterpreteMensajeCliente.Interpretar(TipoMensajeEntrante.RespuestaLista, null, "xyz"));

    [Fact(DisplayName = "023/RF-15: una respuesta de lista \"cat:{id}\" es Seleccion")]
    public void RespuestaLista()
    {
        var id = Guid.NewGuid();
        var intencion = InterpreteMensajeCliente.Interpretar(TipoMensajeEntrante.RespuestaLista, null, $"cat:{id:N}");
        var seleccion = Assert.IsType<IntencionCliente.Seleccion>(intencion);
        Assert.Equal(new SeleccionLista.Categoria(id), seleccion.Valor);
    }
}
