using Restaurante.Infrastructure.WhatsApp;

namespace Restaurante.Infrastructure.Tests.WhatsApp;

public sealed class LimpiadorParametrosPlantillaTests
{
    [Theory(DisplayName = "031/RF-04: Limpiar sustituye saltos, tabuladores y espacios repetidos por un espacio")]
    [InlineData("Ana\nMaría", "Ana María")]
    [InlineData("  a\t\tb   c  ", "a b c")]
    [InlineData("a\r\n\r\nb", "a b")]
    public void Limpiar_colapsa_espacios_en_blanco(string entrada, string esperado)
    {
        Assert.Equal(esperado, LimpiadorParametrosPlantilla.Limpiar(entrada));
    }

    [Theory(DisplayName = "031/RF-04: LimpiarMotivo quita puntos finales y recorta el motivo")]
    [InlineData("Se fue la luz.", "Se fue la luz")]
    [InlineData("Cerramos...\n", "Cerramos")]
    [InlineData("Sin gas", "Sin gas")]
    [InlineData("x. .", "x")]
    [InlineData("Sin luz . . \n.", "Sin luz")]
    [InlineData("...", "Sin detalle")]
    [InlineData(" . .\n", "Sin detalle")]
    public void LimpiarMotivo_quita_puntos_finales(string entrada, string esperado)
    {
        Assert.Equal(esperado, LimpiadorParametrosPlantilla.LimpiarMotivo(entrada));
    }
}
