using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Platillos;
using Restaurante.Application.Features.Variantes;
using Restaurante.Application.Features.Variantes.CambiarEstadoVariante;
using Restaurante.Application.Features.Variantes.EditarVariante;
using Restaurante.Application.Features.Variantes.ListarVariantes;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Tests.Features.Variantes;

public class EditarVarianteTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private readonly ContextoRestauranteFalso _contexto = new(RestauranteId);
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly RelojFijo _reloj = new();

    public EditarVarianteTests()
    {
        _platillos = new(_contexto);
        _variantes = new(_contexto);
    }

    private EditarVarianteHandler Editar() =>
        new(_platillos, _variantes, new ComprobadorUnicidadVariante(_variantes));

    private CambiarEstadoVarianteHandler Estado() => new(_platillos, _variantes);

    private ListarVariantesHandler Listar() => new(_platillos, _variantes);

    private Platillo SembrarPlatillo(Guid? restauranteId = null)
    {
        var platillo = Platillo.Crear(
            restauranteId ?? RestauranteId, Guid.NewGuid(), new DatosPlatillo("Agua", null, null, 1, []), _reloj.Ahora);
        _platillos.Agregar(platillo);
        return platillo;
    }

    private Variante SembrarVariante(
        Guid platilloId, string nombre, decimal precio = 10m, string? sku = null, Guid? restauranteId = null)
    {
        var variante = Variante.Crear(
            restauranteId ?? RestauranteId, platilloId, new DatosVariante(nombre, precio, sku), _reloj.Ahora);
        _variantes.Agregar(variante);
        return variante;
    }

    private static EditarVarianteCommand Comando(Guid id, string nombre, decimal precio, string? sku = null) =>
        new(id, new DatosVarianteDto(nombre, precio, sku));

    [Fact(DisplayName = "007/RF-05: la lista trae las no eliminadas del platillo por precio y nombre")]
    public async Task ListaOrdenadaSinEliminadasNiAjenas()
    {
        var platillo = SembrarPlatillo();
        var otro = SembrarPlatillo();
        SembrarVariante(platillo.Id, "Grande", 30m);
        SembrarVariante(platillo.Id, "Chico", 10m);
        SembrarVariante(platillo.Id, "Bravo", 10m).Desactivar();
        SembrarVariante(platillo.Id, "Borrada", 5m).Eliminar(_reloj.Ahora);
        SembrarVariante(otro.Id, "De otro", 1m);

        var lista = await Listar().Handle(new ListarVariantesQuery(platillo.Id), CancellationToken.None);

        Assert.Equal(["Bravo", "Chico", "Grande"], lista.Select(v => v.Nombre));
        Assert.Equal([false, true, true], lista.Select(v => v.Activa));
    }

    [Fact(DisplayName = "007/RF-06: la lista de un platillo ajeno lanza no encontrado")]
    public async Task ListaDePlatilloAjenoLanzaNoEncontrado()
    {
        var ajeno = SembrarPlatillo(Guid.NewGuid());

        var ex = await Assert.ThrowsAsync<NoEncontradoException>(() =>
            Listar().Handle(new ListarVariantesQuery(ajeno.Id), CancellationToken.None));

        Assert.Equal(MensajesPlatillo.NoEncontrado, ex.Message);
    }

    [Fact(DisplayName = "007/RF-07: editar cambia nombre, precio y SKU")]
    public async Task EditarCambiaNombrePrecioYSku()
    {
        var platillo = SembrarPlatillo();
        var variante = SembrarVariante(platillo.Id, "Chico", 10m, "VIEJO");

        var dto = await Editar().Handle(Comando(variante.Id, " Grande ", 45.5m, " nuevo-1 "), CancellationToken.None);

        Assert.Equal(VarianteDto.Desde(variante), dto);
        Assert.Equal("Grande", dto.Nombre);
        Assert.Equal(45.5m, dto.Precio);
        Assert.Equal("nuevo-1", dto.Sku);
        Assert.Equal(1, _variantes.GuardadosLlamados);
    }

    [Fact(DisplayName = "007/RF-07: cambiar sólo mayúsculas no choca consigo misma")]
    public async Task CambiarSoloMayusculasNoChocaConsigoMisma()
    {
        var platillo = SembrarPlatillo();
        var variante = SembrarVariante(platillo.Id, "1 litro", 10m, "agu-1l");

        var dto = await Editar().Handle(Comando(variante.Id, "1 LITRO", 10m, "AGU-1L"), CancellationToken.None);

        Assert.Equal("1 LITRO", dto.Nombre);
        Assert.Equal("AGU-1L", dto.Sku);
    }

    [Fact(DisplayName = "007/RF-07: el nombre de otra variante del platillo lanza conflicto")]
    public async Task NombreDeOtraVarianteLanzaConflicto()
    {
        var platillo = SembrarPlatillo();
        SembrarVariante(platillo.Id, "Grande");
        var chica = SembrarVariante(platillo.Id, "Chico");

        var ex = await Assert.ThrowsAsync<ConflictoCamposException>(() =>
            Editar().Handle(Comando(chica.Id, " GRANDE ", 10m), CancellationToken.None));

        Assert.Equal([MensajesVariante.NombreRepetido], ex.Errores["nombre"]);
        Assert.Equal("Chico", chica.Nombre);
        Assert.Equal(0, _variantes.GuardadosLlamados);
    }

    [Fact(DisplayName = "007/RF-07: el SKU de otra variante del restaurante lanza conflicto")]
    public async Task SkuDeOtraVarianteLanzaConflicto()
    {
        var platillo = SembrarPlatillo();
        var otro = SembrarPlatillo();
        SembrarVariante(otro.Id, "Grande", sku: "abc-1");
        var chica = SembrarVariante(platillo.Id, "Chico");

        var ex = await Assert.ThrowsAsync<ConflictoCamposException>(() =>
            Editar().Handle(Comando(chica.Id, "Chico", 10m, "ABC-1"), CancellationToken.None));

        Assert.Equal([MensajesVariante.SkuRepetido], ex.Errores["sku"]);
    }

    [Fact(DisplayName = "007/RF-08: desactivar la única variante activa se permite")]
    public async Task DesactivarLaUnicaActivaSePermite()
    {
        var platillo = SembrarPlatillo();
        var variante = SembrarVariante(platillo.Id, "Regular");

        var dto = await Estado().Handle(new CambiarEstadoVarianteCommand(variante.Id, false), CancellationToken.None);

        Assert.False(dto.Activa);
        Assert.False(variante.Activa);
        Assert.Equal(1, _variantes.GuardadosLlamados);
    }

    [Fact(DisplayName = "007/RF-08: una inactiva sigue en la lista y con su SKU reservado")]
    public async Task InactivaSigueEnListaYConSkuReservado()
    {
        var platillo = SembrarPlatillo();
        var variante = SembrarVariante(platillo.Id, "Grande", sku: "abc-1");
        await Estado().Handle(new CambiarEstadoVarianteCommand(variante.Id, false), CancellationToken.None);
        var chica = SembrarVariante(platillo.Id, "Chico");

        var lista = await Listar().Handle(new ListarVariantesQuery(platillo.Id), CancellationToken.None);
        var ex = await Assert.ThrowsAsync<ConflictoCamposException>(() =>
            Editar().Handle(Comando(chica.Id, "Chico", 10m, "ABC-1"), CancellationToken.None));

        Assert.Contains(lista, v => v.Id == variante.Id && !v.Activa);
        Assert.Contains("sku", ex.Errores.Keys);
    }

    [Fact(DisplayName = "007/RF-08: reactivar una variante la activa de nuevo")]
    public async Task ReactivarLaActiva()
    {
        var platillo = SembrarPlatillo();
        var variante = SembrarVariante(platillo.Id, "Grande");
        variante.Desactivar();

        var dto = await Estado().Handle(new CambiarEstadoVarianteCommand(variante.Id, true), CancellationToken.None);

        Assert.True(dto.Activa);
    }

    [Fact(DisplayName = "007/RF-08: el estado sin valor falla la validación")]
    public async Task EstadoSinValorFallaValidacion()
    {
        var resultado = await new CambiarEstadoVarianteValidator()
            .ValidateAsync(new CambiarEstadoVarianteCommand(Guid.NewGuid(), null));

        var error = Assert.Single(resultado.Errors);
        Assert.Equal("El estado es obligatorio", error.ErrorMessage);
    }

    [Fact(DisplayName = "007/RF-07: la edición valida los datos sin prefijo")]
    public async Task EdicionValidaDatosSinPrefijo()
    {
        var resultado = await new EditarVarianteValidator()
            .ValidateAsync(Comando(Guid.NewGuid(), "", 1.005m));

        Assert.Contains(resultado.Errors, e => e.PropertyName == "Nombre");
        Assert.Contains(resultado.Errors, e => e.PropertyName == "Precio");
    }

    public static TheoryData<string> CasosNoDisponibles => new() { "inexistente", "eliminada", "ajena", "platillo-eliminado" };

    [Theory(DisplayName = "007/RF-11: editar o cambiar estado de una variante no disponible lanza no encontrado")]
    [MemberData(nameof(CasosNoDisponibles))]
    public async Task VarianteNoDisponibleLanzaNoEncontrado(string caso)
    {
        var platillo = SembrarPlatillo();
        var id = caso switch
        {
            "eliminada" => Eliminada(platillo).Id,
            "ajena" => SembrarVariante(SembrarPlatillo(Guid.NewGuid()).Id, "Ajena", restauranteId: Guid.NewGuid()).Id,
            "platillo-eliminado" => DePlatilloEliminado().Id,
            _ => Guid.NewGuid(),
        };

        var editar = await Assert.ThrowsAsync<NoEncontradoException>(() =>
            Editar().Handle(Comando(id, "Nuevo", 10m), CancellationToken.None));
        var estado = await Assert.ThrowsAsync<NoEncontradoException>(() =>
            Estado().Handle(new CambiarEstadoVarianteCommand(id, false), CancellationToken.None));

        Assert.Equal(MensajesVariante.NoEncontrada, editar.Message);
        Assert.Equal(MensajesVariante.NoEncontrada, estado.Message);
        Assert.Equal(0, _variantes.GuardadosLlamados);
    }

    private Variante Eliminada(Platillo platillo)
    {
        var variante = SembrarVariante(platillo.Id, "Borrada");
        variante.Eliminar(_reloj.Ahora);
        return variante;
    }

    private Variante DePlatilloEliminado()
    {
        var platillo = SembrarPlatillo();
        var variante = SembrarVariante(platillo.Id, "Huérfana");
        platillo.Eliminar(_reloj.Ahora);
        return variante;
    }
}
