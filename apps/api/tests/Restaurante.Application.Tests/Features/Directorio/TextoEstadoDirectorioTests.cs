using Restaurante.Application.Features.Directorio;
using Restaurante.Application.Features.Sucursales.EstadoAtencion;

namespace Restaurante.Application.Tests.Features.Directorio;

public class TextoEstadoDirectorioTests
{
    [Theory(DisplayName = "008/RF-02: el texto del directorio según el estado")]
    [InlineData(true, null, null, "Abierto")]
    [InlineData(false, "hoy", "18:00", "Cerrado · abre hoy a las 18:00")]
    [InlineData(false, "mañana", "09:00", "Cerrado · abre mañana a las 09:00")]
    [InlineData(false, "lunes", "13:30", "Cerrado · abre lunes a las 13:30")]
    [InlineData(false, null, null, "Cerrado por el momento")]
    public void Texto_segun_el_estado(bool abierta, string? dia, string? hora, string esperado)
    {
        var texto = TextoEstadoDirectorio.De(new EstadoAtencionDetalle(abierta, dia, hora));

        Assert.Equal(esperado, texto);
    }
}
