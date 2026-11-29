using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.GruposModificadores;
using Restaurante.Application.Features.GruposModificadores.ObtenerGruposDePlatillo;
using Restaurante.Application.Features.GruposModificadores.ObtenerGruposDeVariante;
using Restaurante.Application.Features.Platillos;
using Restaurante.Application.Features.Variantes;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Tests.Features.GruposModificadores;

public class ObtenerGruposTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly ContextoRestauranteFalso _contexto = new(RestauranteId);
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;

    public ObtenerGruposTests()
    {
        _platillos = new(_contexto);
        _variantes = new(_contexto);
        _grupos = new(_contexto, _platillos, _variantes);
    }

    private Platillo SembrarPlatillo(string nombre = "Tacos", Guid? restauranteId = null)
    {
        var platillo = Platillo.Crear(
            restauranteId ?? RestauranteId, Guid.NewGuid(), new DatosPlatillo(nombre, null, null, 1, []), Ahora);
        _platillos.Agregar(platillo);
        return platillo;
    }

    private Variante SembrarVariante(Guid platilloId, string nombre, decimal precio = 10m)
    {
        var variante = Variante.Crear(RestauranteId, platilloId, new DatosVariante(nombre, precio, null), Ahora);
        _variantes.Agregar(variante);
        return variante;
    }

    private GrupoModificadores SembrarGrupo(string nombre)
    {
        var grupo = GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores(nombre, 0, 3), Ahora);
        _grupos.Agregar(grupo);
        return grupo;
    }

    private ObtenerGruposDePlatilloHandler HandlerPlatillo() => new(_platillos, _variantes, _grupos);

    private ObtenerGruposDeVarianteHandler HandlerVariante() => new(_platillos, _variantes, _grupos);

    [Fact(DisplayName = "009/RF-16: GET de platillo devuelve sus grupos y los de cada variante")]
    public async Task Platillo_devuelve_sus_grupos_y_los_de_cada_variante()
    {
        var platillo = SembrarPlatillo();
        var chica = SembrarVariante(platillo.Id, "Chica", 10m);
        var grande = SembrarVariante(platillo.Id, "Grande", 20m);
        var salsas = SembrarGrupo("Salsas");
        var extras = SembrarGrupo("Extras");
        var tamano = SembrarGrupo("Tamaño");
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, salsas.Id, platillo.Id, Ahora));
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, extras.Id, platillo.Id, Ahora.AddMinutes(1)));
        _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, tamano.Id, chica.Id, Ahora));

        var dto = await HandlerPlatillo().Handle(new ObtenerGruposDePlatilloQuery(platillo.Id), CancellationToken.None);

        Assert.Equal([salsas.Id, extras.Id], dto.Platillo.Select(g => g.Id));
        Assert.Equal([chica.Id, grande.Id], dto.Variantes.Select(v => v.VarianteId));
        Assert.Equal(["Chica", "Grande"], dto.Variantes.Select(v => v.Nombre));
        Assert.Equal([tamano.Id], dto.Variantes[0].Grupos.Select(g => g.Id));
        Assert.Empty(dto.Variantes[1].Grupos);
        Assert.All(dto.Platillo, g => Assert.Equal(1, g.PlatillosQueLoUsan));
    }

    [Fact(DisplayName = "009/RF-16: un platillo sin variantes ni grupos devuelve listas vacías")]
    public async Task Platillo_sin_nada_devuelve_listas_vacias()
    {
        var platillo = SembrarPlatillo();

        var dto = await HandlerPlatillo().Handle(new ObtenerGruposDePlatilloQuery(platillo.Id), CancellationToken.None);

        Assert.Empty(dto.Platillo);
        Assert.Empty(dto.Variantes);
    }

    [Fact(DisplayName = "009/RF-16: un platillo inexistente, ajeno o eliminado lanza no encontrado")]
    public async Task Platillo_no_disponible_lanza_no_encontrado()
    {
        var ajeno = SembrarPlatillo("Ajeno", Guid.NewGuid());
        var eliminado = SembrarPlatillo("Viejo");
        eliminado.Eliminar(Ahora);

        foreach (var id in new[] { Guid.NewGuid(), ajeno.Id, eliminado.Id })
        {
            var ex = await Assert.ThrowsAsync<NoEncontradoException>(() =>
                HandlerPlatillo().Handle(new ObtenerGruposDePlatilloQuery(id), CancellationToken.None));
            Assert.Equal(MensajesPlatillo.NoEncontrado, ex.Message);
        }
    }

    [Fact(DisplayName = "009/RF-17: GET de variante devuelve primero los del platillo y después los propios")]
    public async Task Variante_devuelve_primero_los_del_platillo_y_despues_los_propios()
    {
        var platillo = SembrarPlatillo();
        var variante = SembrarVariante(platillo.Id, "Chica");
        var propio = SembrarGrupo("Aderezos");
        var delPlatillo = SembrarGrupo("Salsas");
        // El propio se vinculó antes, pero los del platillo van primero.
        _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, propio.Id, variante.Id, Ahora));
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, delPlatillo.Id, platillo.Id, Ahora.AddMinutes(5)));

        var grupos = await HandlerVariante().Handle(new ObtenerGruposDeVarianteQuery(variante.Id), CancellationToken.None);

        Assert.Equal([delPlatillo.Id, propio.Id], grupos.Select(g => g.Id));
    }

    [Fact(DisplayName = "009/RF-17: el grupo de una variante sólo aparece al consultar esa variante")]
    public async Task Grupo_de_una_variante_solo_aparece_en_esa_variante()
    {
        var platillo = SembrarPlatillo();
        var chica = SembrarVariante(platillo.Id, "Chica");
        var grande = SembrarVariante(platillo.Id, "Grande", 20m);
        var grupo = SembrarGrupo("Tamaño");
        _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, grupo.Id, chica.Id, Ahora));

        var deChica = await HandlerVariante().Handle(new ObtenerGruposDeVarianteQuery(chica.Id), CancellationToken.None);
        var deGrande = await HandlerVariante().Handle(new ObtenerGruposDeVarianteQuery(grande.Id), CancellationToken.None);

        Assert.Equal([grupo.Id], deChica.Select(g => g.Id));
        Assert.Empty(deGrande);
    }

    [Fact(DisplayName = "009/RF-17: una variante inexistente, ajena o de platillo eliminado lanza no encontrado")]
    public async Task Variante_no_disponible_lanza_no_encontrado()
    {
        var platillo = SembrarPlatillo();
        var huerfana = SembrarVariante(platillo.Id, "Huérfana");
        platillo.Eliminar(Ahora);

        foreach (var id in new[] { Guid.NewGuid(), huerfana.Id })
        {
            var ex = await Assert.ThrowsAsync<NoEncontradoException>(() =>
                HandlerVariante().Handle(new ObtenerGruposDeVarianteQuery(id), CancellationToken.None));
            Assert.Equal(MensajesVariante.NoEncontrada, ex.Message);
        }
    }
}
