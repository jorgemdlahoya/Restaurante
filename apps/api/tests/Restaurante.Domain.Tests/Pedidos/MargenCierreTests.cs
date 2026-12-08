using Restaurante.Domain.Pedidos;

namespace Restaurante.Domain.Tests.Pedidos;

public class MargenCierreTests
{
    [Theory(DisplayName = "015/RF-11: el margen acepta abierta o abierta hace 30 minutos")]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    public void AceptaAbiertaOAbiertaHaceMargen(bool abiertaAhora, bool abiertaHaceMargen, bool esperado)
    {
        Assert.Equal(esperado, MargenCierre.Acepta(abiertaAhora, abiertaHaceMargen));
    }

    [Fact(DisplayName = "015/RF-11: el margen es de 30 minutos")]
    public void MargenEsDeTreintaMinutos()
    {
        Assert.Equal(TimeSpan.FromMinutes(30), MargenCierre.Margen);
    }
}
