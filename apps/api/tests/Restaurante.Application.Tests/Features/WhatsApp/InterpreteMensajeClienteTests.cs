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

    [Theory(DisplayName = "024/RF-19: «Cancelar», «CANCELAR!» y «cancelár» son Cancelar")]
    [InlineData("Cancelar")]
    [InlineData("CANCELAR!")]
    [InlineData("cancelár")]
    public void Cancelar(string texto) => Assert.IsType<IntencionCliente.Cancelar>(Texto(texto));

    [Fact(DisplayName = "024/RF-13: «carrito» es VerCarrito")]
    public void VerCarrito() => Assert.IsType<IntencionCliente.VerCarrito>(Texto("carrito"));

    [Fact(DisplayName = "024/RF-15: «Terminar.» es Terminar")]
    public void Terminar() => Assert.IsType<IntencionCliente.Terminar>(Texto("Terminar."));

    [Theory(DisplayName = "024/RF-05: dígitos y palabras numéricas son Cantidad")]
    [InlineData("4", 4)]
    [InlineData("  12 ", 12)]
    [InlineData("099", 99)]
    [InlineData("dos", 2)]
    [InlineData("Una", 1)]
    [InlineData("DIEZ", 10)]
    [InlineData("0", 0)]
    [InlineData("100", 100)]
    public void Cantidades(string texto, int esperado) =>
        Assert.Equal(new IntencionCliente.Cantidad(esperado), Texto(texto));

    [Theory(DisplayName = "024/RF-06: textos que no son una cantidad no son Cantidad")]
    [InlineData("-1")]
    [InlineData("2.5")]
    [InlineData("1 000")]
    [InlineData("x3")]
    [InlineData("once")]
    [InlineData("1000")]
    public void NoSonCantidad(string texto) => Assert.IsType<IntencionCliente.NoReconocido>(Texto(texto));

    [Fact(DisplayName = "024/RF-21: «hola» sigue siendo Saludo y un texto libre NoReconocido")]
    public void SaludoYLibre()
    {
        Assert.IsType<IntencionCliente.Saludo>(Texto("hola"));
        Assert.IsType<IntencionCliente.NoReconocido>(Texto("quiero dos tacos"));
    }
}
