using Restaurante.Domain.Pedidos;

namespace Restaurante.Domain.Tests.Pedidos;

public class TelefonoMexicoTests
{
    [Theory(DisplayName = "015/RF-03: normaliza el teléfono de México")]
    [InlineData("55 1234 5678", "+525512345678")]
    [InlineData("(55) 1234-5678", "+525512345678")]
    [InlineData("5512345678", "+525512345678")]
    [InlineData("551234567", null)]
    [InlineData("55123456789", null)]
    [InlineData("55-ABCD-5678", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Normalizar_DevuelveE164ONull(string? telefono, string? esperado)
    {
        Assert.Equal(esperado, TelefonoMexico.Normalizar(telefono));
    }
}
