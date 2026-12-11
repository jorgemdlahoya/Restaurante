using Restaurante.Infrastructure.Seguridad;

namespace Restaurante.Infrastructure.Tests.Seguridad;

public sealed class GeneradorCodigoVinculacionTests
{
    [Fact(DisplayName = "021/RF-07: Generar devuelve un código base64url de 43 caracteres y su huella SHA-256 de 64 hex")]
    public void Generar_devuelve_codigo_base64url_y_huella_sha256()
    {
        var (codigo, huella) = new GeneradorCodigoVinculacion().Generar();

        Assert.Equal(43, codigo.Length);
        Assert.Matches("^[A-Za-z0-9_-]{43}$", codigo);
        Assert.Equal(64, huella.Length);
        Assert.Matches("^[0-9a-f]{64}$", huella);
    }

    [Fact(DisplayName = "021/RF-07: dos códigos generados son distintos y Huella(codigo) coincide con la huella")]
    public void Codigos_distintos_y_huella_coincide()
    {
        var generador = new GeneradorCodigoVinculacion();

        var a = generador.Generar();
        var b = generador.Generar();

        Assert.NotEqual(a.Codigo, b.Codigo);
        Assert.NotEqual(a.Huella, b.Huella);
        Assert.Equal(a.Huella, generador.Huella(a.Codigo));
        Assert.Equal(b.Huella, generador.Huella(b.Codigo));
    }
}
