using Restaurante.Domain.Menu;

namespace Restaurante.Domain.Tests.Menu;

public class ReglaSeleccionTests
{
    public static TheoryData<int?, int?, string?, string?> Casos => new()
    {
        { null, 1, "minimo", "El mínimo es obligatorio" },
        { 0, null, "maximo", "El máximo es obligatorio" },
        { -1, 1, "minimo", "El mínimo debe estar entre 0 y 10" },
        { 11, 11, "minimo", "El mínimo debe estar entre 0 y 10" },
        { 0, 0, "maximo", "El máximo debe estar entre 1 y 10" },
        { 0, 11, "maximo", "El máximo debe estar entre 1 y 10" },
        { 3, 2, "minimo", "El mínimo no puede ser mayor que el máximo" },
        { 0, 1, null, null },
        { 2, 2, null, null },
        { 10, 10, null, null },
    };

    [Theory(DisplayName = "009/RF-02: valida mínimo y máximo")]
    [MemberData(nameof(Casos))]
    public void Errores_ValidaMinimoYMaximo(int? minimo, int? maximo, string? campo, string? mensaje)
    {
        var errores = ReglaSeleccion.Errores(minimo, maximo);

        if (campo is null)
        {
            Assert.Empty(errores);
            return;
        }

        // (11, 11) además tiene el máximo fuera de rango: se comprueba el campo esperado, no que sea el único.
        Assert.Equal([mensaje!], errores[campo]);
    }

    [Fact(DisplayName = "009/RF-02: informa los errores de ambos campos a la vez")]
    public void Errores_AmbosCamposInvalidos_InformaAmbos()
    {
        var errores = ReglaSeleccion.Errores(-1, 0);

        Assert.Equal(["El mínimo debe estar entre 0 y 10"], errores["minimo"]);
        Assert.Equal(["El máximo debe estar entre 1 y 10"], errores["maximo"]);
    }
}
