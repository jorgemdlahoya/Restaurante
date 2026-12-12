using Restaurante.Domain.WhatsApp;

namespace Restaurante.Domain.Tests.WhatsApp;

public class TelefonoWhatsAppTests
{
    [Fact(DisplayName = "023/RF-06: 5215512345678 se normaliza a +525512345678")]
    public void Normalizar_Con521()
    {
        Assert.Equal("+525512345678", TelefonoWhatsApp.Normalizar("5215512345678"));
    }

    [Fact(DisplayName = "023/RF-06: 525512345678 se normaliza a +525512345678")]
    public void Normalizar_Con52()
    {
        Assert.Equal("+525512345678", TelefonoWhatsApp.Normalizar("525512345678"));
    }

    [Theory(DisplayName = "023/RF-06: un número de otro país, con letras o con 11 dígitos tras 52 da null")]
    [InlineData("14155550123")]
    [InlineData("52551234567a")]
    [InlineData("5255123456789")]
    [InlineData("52155123456789")]
    [InlineData("")]
    [InlineData(null)]
    public void Normalizar_Invalido(string? waId)
    {
        Assert.Null(TelefonoWhatsApp.Normalizar(waId));
    }
}
