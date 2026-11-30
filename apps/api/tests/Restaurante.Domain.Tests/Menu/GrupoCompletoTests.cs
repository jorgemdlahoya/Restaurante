using Restaurante.Domain.Menu;

namespace Restaurante.Domain.Tests.Menu;

public class GrupoCompletoTests
{
    [Theory(DisplayName = "011/RF-12: decide si un grupo está completo")]
    [InlineData(0, 1, 0, false)]
    [InlineData(0, 1, 1, true)]
    [InlineData(2, 2, 1, false)]
    [InlineData(2, 2, 2, true)]
    [InlineData(0, 5, 1, true)]
    [InlineData(1, 3, 0, false)]
    public void Es_SegunMinimoYOpcionesActivas(int minimo, int maximo, int activas, bool esperado)
    {
        var grupo = GrupoModificadores.Crear(
            Guid.NewGuid(), new DatosGrupoModificadores("Salsas", minimo, maximo), DateTimeOffset.UnixEpoch);

        Assert.Equal(esperado, GrupoCompleto.Es(grupo, activas));
    }
}
