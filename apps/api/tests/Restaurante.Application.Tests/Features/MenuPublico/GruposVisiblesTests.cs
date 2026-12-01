using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.MenuPublico;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Tests.Features.MenuPublico;

public class GruposVisiblesTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static GrupoModificadores Grupo(int minimo, int maximo) =>
        GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores("Grupo", minimo, maximo), Ahora);

    [Fact(DisplayName = "012/RF-04: sólo los grupos activos y completos cuentan como visibles")]
    public void SoloLosGruposCompletosCuentanComoVisibles()
    {
        var platilloCompleto = Guid.NewGuid();
        var platilloIncompleto = Guid.NewGuid();
        var varianteCompleta = Guid.NewGuid();
        var varianteSinOpciones = Guid.NewGuid();
        var vinculos = new[]
        {
            new VinculoDeGrupoActivo(platilloCompleto, null, Grupo(0, 2), 1),
            new VinculoDeGrupoActivo(platilloIncompleto, null, Grupo(2, 3), 1),
            new VinculoDeGrupoActivo(null, varianteCompleta, Grupo(1, 1), 1),
            new VinculoDeGrupoActivo(null, varianteSinOpciones, Grupo(0, 1), 0),
        };

        var (platillos, variantes) = GruposVisibles.De(vinculos);

        Assert.Equal([platilloCompleto], platillos);
        Assert.Equal([varianteCompleta], variantes);
    }
}
