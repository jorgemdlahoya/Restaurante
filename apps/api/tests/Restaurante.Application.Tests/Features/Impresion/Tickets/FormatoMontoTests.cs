using Restaurante.Application.Features.Impresion.Tickets;

namespace Restaurante.Application.Tests.Features.Impresion.Tickets;

/// <summary>Formato de montos e IVA incluido del ticket (022/RF-09, RF-10).</summary>
public class FormatoMontoTests
{
    [Fact(DisplayName = "022/RF-09: 1234.5 se formatea $1,234.50 y 0.5 como $0.50")]
    public void Formatea_con_miles_y_dos_decimales()
    {
        Assert.Equal("$1,234.50", FormatoMonto.Formatear(1234.5m));
        Assert.Equal("$0.50", FormatoMonto.Formatear(0.5m));
    }

    [Fact(DisplayName = "022/RF-10: el IVA incluido de 116.00 es 16.00 y el de 115.00 es 15.86")]
    public void Iva_incluido()
    {
        Assert.Equal(16.00m, FormatoMonto.IvaIncluido(116.00m));
        Assert.Equal(15.86m, FormatoMonto.IvaIncluido(115.00m));
        Assert.Equal(16m, FormatoMonto.TasaIva);
    }
}
