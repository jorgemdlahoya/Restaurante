using Restaurante.Domain.Menu;

namespace Restaurante.Domain.Tests.Menu;

public class PrecioExtraTests
{
    public static TheoryData<decimal?, string?> Casos => new()
    {
        { null, "El costo extra es obligatorio" },
        { -0.01m, "El costo extra no puede ser negativo" },
        { 100_000m, "El costo extra no puede superar 99,999.99" },
        { 1.005m, "El costo extra debe tener como máximo 2 decimales" },
        { 0m, null },
        { 10.5m, null },
        { 99_999.99m, null },
    };

    [Theory(DisplayName = "011/RF-02: valida el costo extra")]
    [MemberData(nameof(Casos))]
    public void Errores_DevuelveElMensajeEsperado(decimal? precio, string? mensaje)
    {
        var errores = PrecioExtra.Errores(precio);

        if (mensaje is null)
        {
            Assert.Empty(errores);
        }
        else
        {
            Assert.Equal([mensaje], errores);
        }
    }
}
