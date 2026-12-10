using Restaurante.Domain.Pedidos;

namespace Restaurante.Domain.Tests.Pedidos;

public class CodigoVerificacionTests
{
    [Fact(DisplayName = "016/RF-01: el código tiene 4 dígitos con ceros a la izquierda")]
    public void CodigoTieneCuatroDigitos()
    {
        Assert.Equal(4, CodigoVerificacion.Longitud);
        for (var i = 0; i < 1000; i++)
        {
            var codigo = CodigoVerificacion.Generar();
            Assert.Equal(4, codigo.Length);
            Assert.All(codigo, c => Assert.True(c is >= '0' and <= '9'));
        }
    }

    [Fact(DisplayName = "016/RF-01: el hash depende de la sal y coincide sólo con el mismo código")]
    public void HashDependeDeLaSal()
    {
        var sal1 = CodigoVerificacion.NuevaSal();
        var sal2 = CodigoVerificacion.NuevaSal();
        Assert.Equal(16, sal1.Length);
        Assert.NotEqual(sal1, sal2);

        var hash = CodigoVerificacion.Hash("0042", sal1);
        Assert.NotEqual(hash, CodigoVerificacion.Hash("0042", sal2));
        Assert.True(CodigoVerificacion.Coincide("0042", sal1, hash));
        Assert.False(CodigoVerificacion.Coincide("0043", sal1, hash));
        Assert.False(CodigoVerificacion.Coincide("0042", sal2, hash));
    }
}
