using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.GruposModificadores;
using Restaurante.Application.Features.GruposModificadores.DesvincularGrupoDePlatillo;
using Restaurante.Application.Features.GruposModificadores.DesvincularGrupoDeVariante;
using Restaurante.Application.Features.GruposModificadores.VincularGrupoAPlatillo;
using Restaurante.Application.Features.GruposModificadores.VincularGrupoAVariante;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Tests.Features.GruposModificadores;

public class VincularGrupoTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private readonly ContextoRestauranteFalso _contexto = new(RestauranteId);
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly RelojFijo _reloj = new();

    public VincularGrupoTests()
    {
        _platillos = new(_contexto);
        _variantes = new(_contexto);
        _grupos = new(_contexto, _platillos, _variantes);
    }

    private VincularGrupoAPlatilloHandler HandlerPlatillo() => new(_platillos, _variantes, _grupos, _reloj);

    private VincularGrupoAVarianteHandler HandlerVariante() => new(_platillos, _variantes, _grupos, _reloj);

    private Platillo SembrarPlatillo(Guid? restauranteId = null)
    {
        var platillo = Platillo.Crear(
            restauranteId ?? RestauranteId, Guid.NewGuid(), new DatosPlatillo("Tacos", null, null, 1, []), _reloj.Ahora);
        _platillos.Agregar(platillo);
        return platillo;
    }

    private Variante SembrarVariante(Guid platilloId, string nombre)
    {
        var variante = Variante.Crear(RestauranteId, platilloId, new DatosVariante(nombre, 10m, null), _reloj.Ahora);
        _variantes.Agregar(variante);
        return variante;
    }

    private GrupoModificadores SembrarGrupo(string nombre = "Salsas", Guid? restauranteId = null)
    {
        var grupo = GrupoModificadores.Crear(
            restauranteId ?? RestauranteId, new DatosGrupoModificadores(nombre, 0, 3), _reloj.Ahora);
        _grupos.Agregar(grupo);
        return grupo;
    }

    [Fact(DisplayName = "009/RF-10: vincular a un platillo agrega el vínculo con la hora del reloj y guarda una vez")]
    public async Task VinculaAlPlatillo()
    {
        var platillo = SembrarPlatillo();
        var grupo = SembrarGrupo();
        var hora = new DateTimeOffset(2031, 5, 6, 7, 8, 9, TimeSpan.Zero);
        _reloj.Ahora = hora;

        await HandlerPlatillo().Handle(new VincularGrupoAPlatilloCommand(platillo.Id, grupo.Id), CancellationToken.None);

        var vinculo = Assert.Single(_grupos.VinculosPlatillo);
        Assert.Equal((RestauranteId, grupo.Id, platillo.Id, hora),
            (vinculo.RestauranteId, vinculo.GrupoId, vinculo.PlatilloId, vinculo.VinculadoEn));
        Assert.Equal(1, _grupos.GuardadosLlamados);
    }

    [Fact(DisplayName = "009/RF-10: vincular al platillo absorbe los vínculos de sus variantes")]
    public async Task VincularAlPlatilloAbsorbeLasVariantes()
    {
        var platillo = SembrarPlatillo();
        var v1 = SembrarVariante(platillo.Id, "Chica");
        var v2 = SembrarVariante(platillo.Id, "Grande");
        var otroPlatillo = SembrarPlatillo();
        var ajena = SembrarVariante(otroPlatillo.Id, "Ajena");
        var grupo = SembrarGrupo();
        var otroGrupo = SembrarGrupo("Extras");
        foreach (var variante in new[] { v1, v2, ajena })
        {
            _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, grupo.Id, variante.Id, _reloj.Ahora));
        }

        _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, otroGrupo.Id, v1.Id, _reloj.Ahora));

        await HandlerPlatillo().Handle(new VincularGrupoAPlatilloCommand(platillo.Id, grupo.Id), CancellationToken.None);

        Assert.Single(_grupos.VinculosPlatillo);
        // Quedan: el otro grupo en V1 y el mismo grupo en la variante de otro platillo.
        Assert.Equal(
            [(grupo.Id, ajena.Id), (otroGrupo.Id, v1.Id)],
            _grupos.VinculosVariante.Select(v => (v.GrupoId, v.VarianteId)).ToList());
        Assert.Equal(1, _grupos.GuardadosLlamados);
    }

    [Fact(DisplayName = "009/RF-11: vincular a una variante agrega sólo el vínculo de esa variante")]
    public async Task VinculaALaVariante()
    {
        var platillo = SembrarPlatillo();
        var variante = SembrarVariante(platillo.Id, "Chica");
        SembrarVariante(platillo.Id, "Grande");
        var grupo = SembrarGrupo();

        await HandlerVariante().Handle(new VincularGrupoAVarianteCommand(variante.Id, grupo.Id), CancellationToken.None);

        var vinculo = Assert.Single(_grupos.VinculosVariante);
        Assert.Equal((RestauranteId, grupo.Id, variante.Id, _reloj.Ahora),
            (vinculo.RestauranteId, vinculo.GrupoId, vinculo.VarianteId, vinculo.VinculadoEn));
        Assert.Empty(_grupos.VinculosPlatillo);
        Assert.Equal(1, _grupos.GuardadosLlamados);
    }

    [Fact(DisplayName = "009/RF-12: vincular dos veces al mismo platillo o variante da conflicto El grupo ya está vinculado")]
    public async Task VincularDosVecesDaConflicto()
    {
        var platillo = SembrarPlatillo();
        var variante = SembrarVariante(platillo.Id, "Chica");
        var grupo = SembrarGrupo();
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, grupo.Id, platillo.Id, _reloj.Ahora));
        _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, grupo.Id, variante.Id, _reloj.Ahora));
        var guardados = _grupos.GuardadosLlamados;

        var enPlatillo = await Assert.ThrowsAsync<ConflictoException>(() =>
            HandlerPlatillo().Handle(new VincularGrupoAPlatilloCommand(platillo.Id, grupo.Id), CancellationToken.None));
        var enVariante = await Assert.ThrowsAsync<ConflictoException>(() =>
            HandlerVariante().Handle(new VincularGrupoAVarianteCommand(variante.Id, grupo.Id), CancellationToken.None));

        Assert.Equal(MensajesGrupo.YaVinculado, enPlatillo.Message);
        Assert.Equal(MensajesGrupo.YaVinculado, enVariante.Message);
        Assert.Equal(guardados, _grupos.GuardadosLlamados);
    }

    [Fact(DisplayName = "009/RF-12: vincular a una variante un grupo de su platillo da conflicto El grupo ya aplica a todo el platillo")]
    public async Task GrupoDelPlatilloNoSeVinculaALaVariante()
    {
        var platillo = SembrarPlatillo();
        var variante = SembrarVariante(platillo.Id, "Chica");
        var grupo = SembrarGrupo();
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, grupo.Id, platillo.Id, _reloj.Ahora));

        var ex = await Assert.ThrowsAsync<ConflictoException>(() =>
            HandlerVariante().Handle(new VincularGrupoAVarianteCommand(variante.Id, grupo.Id), CancellationToken.None));

        Assert.Equal(MensajesGrupo.YaEnPlatillo, ex.Message);
        Assert.Empty(_grupos.VinculosVariante);
        Assert.Equal(0, _grupos.GuardadosLlamados);
    }

    [Fact(DisplayName = "009/RF-12: un doble vínculo que llega al guardado se traduce a conflicto como la base")]
    public async Task DobleVinculoEnElGuardadoDaConflicto()
    {
        var platillo = SembrarPlatillo();
        var grupo = SembrarGrupo();
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, grupo.Id, platillo.Id, _reloj.Ahora));
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, grupo.Id, platillo.Id, _reloj.Ahora));

        var ex = await Assert.ThrowsAsync<ConflictoException>(() => _grupos.GuardarCambiosAsync(CancellationToken.None));

        Assert.Equal(MensajesGrupo.YaVinculado, ex.Message);
    }

    [Fact(DisplayName = "009/RF-13: un grupo inactivo sí se puede vincular")]
    public async Task GrupoInactivoSeVincula()
    {
        var platillo = SembrarPlatillo();
        var variante = SembrarVariante(platillo.Id, "Chica");
        var grupo = SembrarGrupo();
        grupo.Desactivar();

        await HandlerPlatillo().Handle(new VincularGrupoAPlatilloCommand(platillo.Id, grupo.Id), CancellationToken.None);
        _grupos.VinculosPlatillo.Clear();
        await HandlerVariante().Handle(new VincularGrupoAVarianteCommand(variante.Id, grupo.Id), CancellationToken.None);

        Assert.Single(_grupos.VinculosVariante);
    }

    [Fact(DisplayName = "009/RF-13: destinos o grupos inexistentes, eliminados o de otro restaurante lanzan no encontrado")]
    public async Task NoDisponiblesLanzanNoEncontrado()
    {
        var platillo = SembrarPlatillo();
        var ajeno = SembrarPlatillo(Guid.NewGuid());
        var eliminado = SembrarPlatillo();
        eliminado.Eliminar(_reloj.Ahora);
        var varianteDeEliminado = SembrarVariante(eliminado.Id, "Chica");
        var varianteBorrada = SembrarVariante(platillo.Id, "Borrada");
        varianteBorrada.Eliminar(_reloj.Ahora);
        var variante = SembrarVariante(platillo.Id, "Chica");
        var grupo = SembrarGrupo();
        var grupoBorrado = SembrarGrupo("Borrado");
        grupoBorrado.Eliminar(_reloj.Ahora);
        var grupoAjeno = SembrarGrupo("Ajeno", Guid.NewGuid());

        foreach (var id in new[] { Guid.NewGuid(), ajeno.Id, eliminado.Id })
        {
            var ex = await Assert.ThrowsAsync<NoEncontradoException>(() =>
                HandlerPlatillo().Handle(new VincularGrupoAPlatilloCommand(id, grupo.Id), CancellationToken.None));
            Assert.Equal("Platillo no encontrado", ex.Message);
        }

        foreach (var id in new[] { Guid.NewGuid(), varianteBorrada.Id, varianteDeEliminado.Id })
        {
            var ex = await Assert.ThrowsAsync<NoEncontradoException>(() =>
                HandlerVariante().Handle(new VincularGrupoAVarianteCommand(id, grupo.Id), CancellationToken.None));
            Assert.Equal("Variante no encontrada", ex.Message);
        }

        foreach (var id in new[] { Guid.NewGuid(), grupoBorrado.Id, grupoAjeno.Id })
        {
            var enPlatillo = await Assert.ThrowsAsync<NoEncontradoException>(() =>
                HandlerPlatillo().Handle(new VincularGrupoAPlatilloCommand(platillo.Id, id), CancellationToken.None));
            var enVariante = await Assert.ThrowsAsync<NoEncontradoException>(() =>
                HandlerVariante().Handle(new VincularGrupoAVarianteCommand(variante.Id, id), CancellationToken.None));
            Assert.Equal(MensajesGrupo.NoEncontrado, enPlatillo.Message);
            Assert.Equal(MensajesGrupo.NoEncontrado, enVariante.Message);
        }

        Assert.Empty(_grupos.VinculosPlatillo);
        Assert.Empty(_grupos.VinculosVariante);
        Assert.Equal(0, _grupos.GuardadosLlamados);
    }

    [Fact(DisplayName = "009/RF-13: el validador exige un grupoId presente y distinto de vacío")]
    public void ValidadorExigeGrupo()
    {
        var platillo = Guid.NewGuid();
        foreach (var grupoId in new Guid?[] { null, Guid.Empty })
        {
            var errPlatillo = new VincularGrupoAPlatilloValidator().Validate(new VincularGrupoAPlatilloCommand(platillo, grupoId));
            var errVariante = new VincularGrupoAVarianteValidator().Validate(new VincularGrupoAVarianteCommand(platillo, grupoId));
            foreach (var resultado in new[] { errPlatillo, errVariante })
            {
                var error = Assert.Single(resultado.Errors);
                Assert.Equal("GrupoId", error.PropertyName);
                Assert.Equal("El grupo es obligatorio", error.ErrorMessage);
            }
        }

        Assert.True(new VincularGrupoAPlatilloValidator()
            .Validate(new VincularGrupoAPlatilloCommand(platillo, Guid.NewGuid())).IsValid);
    }

    [Fact(DisplayName = "009/RF-14: desvincular quita el vínculo del platillo o de la variante")]
    public async Task Desvincula()
    {
        var platillo = SembrarPlatillo();
        var variante = SembrarVariante(platillo.Id, "Chica");
        var grupo = SembrarGrupo();
        var otro = SembrarGrupo("Extras");
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, grupo.Id, platillo.Id, _reloj.Ahora));
        _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, otro.Id, variante.Id, _reloj.Ahora));

        await new DesvincularGrupoDePlatilloHandler(_platillos, _grupos)
            .Handle(new DesvincularGrupoDePlatilloCommand(platillo.Id, grupo.Id), CancellationToken.None);
        await new DesvincularGrupoDeVarianteHandler(_platillos, _variantes, _grupos)
            .Handle(new DesvincularGrupoDeVarianteCommand(variante.Id, otro.Id), CancellationToken.None);

        Assert.Empty(_grupos.VinculosPlatillo);
        Assert.Empty(_grupos.VinculosVariante);
        Assert.Equal(2, _grupos.GuardadosLlamados);
    }

    [Fact(DisplayName = "009/RF-14: desvincular un vínculo inexistente lanza no encontrado y un destino inexistente va primero")]
    public async Task DesvincularInexistente()
    {
        var platillo = SembrarPlatillo();
        var variante = SembrarVariante(platillo.Id, "Chica");
        var grupo = SembrarGrupo();
        var dePlatillo = new DesvincularGrupoDePlatilloHandler(_platillos, _grupos);
        var deVariante = new DesvincularGrupoDeVarianteHandler(_platillos, _variantes, _grupos);

        var sinVinculoP = await Assert.ThrowsAsync<NoEncontradoException>(() =>
            dePlatillo.Handle(new DesvincularGrupoDePlatilloCommand(platillo.Id, grupo.Id), CancellationToken.None));
        var sinVinculoV = await Assert.ThrowsAsync<NoEncontradoException>(() =>
            deVariante.Handle(new DesvincularGrupoDeVarianteCommand(variante.Id, grupo.Id), CancellationToken.None));
        var sinPlatillo = await Assert.ThrowsAsync<NoEncontradoException>(() =>
            dePlatillo.Handle(new DesvincularGrupoDePlatilloCommand(Guid.NewGuid(), grupo.Id), CancellationToken.None));
        var sinVariante = await Assert.ThrowsAsync<NoEncontradoException>(() =>
            deVariante.Handle(new DesvincularGrupoDeVarianteCommand(Guid.NewGuid(), grupo.Id), CancellationToken.None));

        Assert.Equal(MensajesGrupo.VinculoNoEncontrado, sinVinculoP.Message);
        Assert.Equal(MensajesGrupo.VinculoNoEncontrado, sinVinculoV.Message);
        Assert.Equal("Platillo no encontrado", sinPlatillo.Message);
        Assert.Equal("Variante no encontrada", sinVariante.Message);
        Assert.Equal(0, _grupos.GuardadosLlamados);
    }

    [Fact(DisplayName = "009/RNF-01: no se vincula un grupo de otro restaurante a un platillo propio")]
    public async Task GrupoAjenoNoSeVincula()
    {
        var platillo = SembrarPlatillo();
        var grupoAjeno = SembrarGrupo("Ajeno", Guid.NewGuid());

        await Assert.ThrowsAsync<NoEncontradoException>(() =>
            HandlerPlatillo().Handle(new VincularGrupoAPlatilloCommand(platillo.Id, grupoAjeno.Id), CancellationToken.None));

        Assert.Empty(_grupos.VinculosPlatillo);
    }
}
