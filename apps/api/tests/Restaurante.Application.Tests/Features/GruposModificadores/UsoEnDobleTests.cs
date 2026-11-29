using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Tests.Features.GruposModificadores;

/// <summary>Fija la semántica del uso del doble en memoria, que T-05 y T-06 reutilizan.</summary>
public class UsoEnDobleTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private readonly ContextoRestauranteFalso _contexto = new(RestauranteId);
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly DateTimeOffset _ahora = new RelojFijo().Ahora;

    public UsoEnDobleTests()
    {
        _platillos = new(_contexto);
        _variantes = new(_contexto);
        _grupos = new(_contexto, _platillos, _variantes);
    }

    private GrupoModificadores Grupo(Guid? restauranteId = null)
    {
        var grupo = GrupoModificadores.Crear(
            restauranteId ?? RestauranteId, new DatosGrupoModificadores("Salsas", 0, 3), _ahora);
        _grupos.Agregar(grupo);
        return grupo;
    }

    private Platillo Platillo(Guid? restauranteId = null)
    {
        var platillo = Domain.Menu.Platillo.Crear(
            restauranteId ?? RestauranteId, Guid.NewGuid(), new DatosPlatillo("Taco", null, null, 1, []), _ahora);
        _platillos.Agregar(platillo);
        return platillo;
    }

    private Variante Variante(Platillo platillo)
    {
        var variante = Domain.Menu.Variante.Crear(
            platillo.RestauranteId, platillo.Id, new DatosVariante("Grande", 10m, null), _ahora);
        _variantes.Agregar(variante);
        return variante;
    }

    [Fact(DisplayName = "009/RF-04: el uso cuenta una vez al platillo vinculado directo y por su variante")]
    public async Task PlatilloPorDosRutasCuentaUno()
    {
        var grupo = Grupo();
        var platillo = Platillo();
        var variante = Variante(platillo);
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, grupo.Id, platillo.Id, _ahora));
        _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, grupo.Id, variante.Id, _ahora));

        Assert.Equal(1, await _grupos.ContarPlatillosQueLoUsanAsync(grupo.Id, CancellationToken.None));
        Assert.Equal(1, Assert.Single(await _grupos.ListarConUsoAsync(CancellationToken.None)).PlatillosQueLoUsan);
    }

    [Fact(DisplayName = "009/RF-04: el uso no cuenta platillos eliminados, variantes eliminadas ni vínculos de otro restaurante")]
    public async Task UsoExcluyeEliminadosYAjenos()
    {
        var grupo = Grupo();
        var eliminado = Platillo();
        eliminado.Eliminar(_ahora);
        var conVarianteEliminada = Platillo();
        var varianteEliminada = Variante(conVarianteEliminada);
        varianteEliminada.Eliminar(_ahora);
        var ajeno = Platillo(Guid.NewGuid());
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, grupo.Id, eliminado.Id, _ahora));
        _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, grupo.Id, varianteEliminada.Id, _ahora));
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(Guid.NewGuid(), grupo.Id, ajeno.Id, _ahora));

        Assert.Equal(0, await _grupos.ContarPlatillosQueLoUsanAsync(grupo.Id, CancellationToken.None));
    }

    [Fact(DisplayName = "009/RF-04: pedir el uso sin los dobles de platillos y variantes falla explícitamente")]
    public async Task UsoSinDoblesLanza()
    {
        var sinDobles = new GrupoModificadoresRepositoryEnMemoria(_contexto);
        var grupo = GrupoModificadores.Crear(
            RestauranteId, new DatosGrupoModificadores("Salsas", 0, 3), _ahora);
        sinDobles.Agregar(grupo);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sinDobles.ContarPlatillosQueLoUsanAsync(grupo.Id, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sinDobles.ListarConUsoAsync(CancellationToken.None));
    }
}
