using Restaurante.Domain.Menu;

namespace Restaurante.Domain.Tests.Menu;

public class MarcasAgotadoTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact(DisplayName = "010/RF-02: una marca de platillo guarda sucursal, platillo, usuario y fecha")]
    public void PlatilloAgotado_GuardaSusDatos()
    {
        var restauranteId = Guid.NewGuid();
        var sucursalId = Guid.NewGuid();
        var platilloId = Guid.NewGuid();
        var usuarioId = Guid.NewGuid();

        var marca = PlatilloAgotado.Crear(restauranteId, sucursalId, platilloId, usuarioId, Ahora);

        Assert.Equal(restauranteId, marca.RestauranteId);
        Assert.Equal(sucursalId, marca.SucursalId);
        Assert.Equal(platilloId, marca.PlatilloId);
        Assert.Equal(usuarioId, marca.MarcadoPor);
        Assert.Equal(Ahora, marca.MarcadoEn);
    }

    [Fact(DisplayName = "010/RF-03: una marca de variante guarda sucursal, variante, usuario y fecha")]
    public void VarianteAgotada_GuardaSusDatos()
    {
        var restauranteId = Guid.NewGuid();
        var sucursalId = Guid.NewGuid();
        var varianteId = Guid.NewGuid();
        var usuarioId = Guid.NewGuid();

        var marca = VarianteAgotada.Crear(restauranteId, sucursalId, varianteId, usuarioId, Ahora);

        Assert.Equal(restauranteId, marca.RestauranteId);
        Assert.Equal(sucursalId, marca.SucursalId);
        Assert.Equal(varianteId, marca.VarianteId);
        Assert.Equal(usuarioId, marca.MarcadoPor);
        Assert.Equal(Ahora, marca.MarcadoEn);
    }
}
