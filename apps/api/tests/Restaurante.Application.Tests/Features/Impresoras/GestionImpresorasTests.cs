using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Impresoras;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Impresion;

namespace Restaurante.Application.Tests.Features.Impresoras;

public class GestionImpresorasTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private static readonly Guid SucursalId = Guid.NewGuid();
    private static readonly string[] Ambas = ["Mostrador", "Cocina"];

    private readonly ContextoRestauranteFalso _restaurante = new(RestauranteId);
    private readonly ContextoSucursalFalso _sucursal = new(SucursalId);
    private readonly RelojFijo _reloj = new();
    private readonly GeneradorCodigoFalso _generador = new();
    private readonly DispositivosImpresionEnMemoria _repo;

    public GestionImpresorasTests() => _repo = new(_sucursal);

    private DispositivoImpresion Sembrar(
        string nombre, Guid? sucursal = null, EstacionImpresion estaciones = EstacionImpresion.Cocina,
        string huella = "h0")
    {
        var d = DispositivoImpresion.Crear(
            RestauranteId, sucursal ?? SucursalId, nombre, AnchoPapel.Mm80, estaciones, huella, _reloj.Ahora);
        _repo.Agregar(d);
        return d;
    }

    private CrearImpresoraHandler Crear() => new(_repo, _generador, _restaurante, _sucursal, _reloj);

    [Fact(DisplayName = "021/RF-01: la lista trae las impresoras activas de la sucursal ordenadas por nombre sin distinguir mayúsculas")]
    public async Task ListaOrdenadaYSoloActivasDeLaSucursal()
    {
        Sembrar("barra");
        Sembrar("Zeta", estaciones: EstacionImpresion.Cocina | EstacionImpresion.Mostrador);
        Sembrar("Alfa");
        Sembrar("Baja").DarDeBaja(_reloj.Ahora);
        Sembrar("Otra sucursal", sucursal: Guid.NewGuid());

        var lista = await new ListarImpresorasHandler(_repo).Handle(new ListarImpresorasQuery(), CancellationToken.None);

        Assert.Equal(["Alfa", "barra", "Zeta"], lista.Select(i => i.Nombre));
        Assert.Equal(80, lista[0].Ancho);
        Assert.Equal(["Cocina"], lista[0].Estaciones);
        Assert.Equal(Ambas, lista[2].Estaciones);
    }

    [Fact(DisplayName = "021/RF-02: el alta guarda la huella y devuelve el código en claro; el ancho omitido es 58")]
    public async Task AltaGuardaHuellaYDevuelveCodigo()
    {
        var dto = await Crear().Handle(
            new CrearImpresoraCommand("  Barra  ", null, ["Cocina", "Mostrador"]), CancellationToken.None);

        var guardada = Assert.Single(_repo.Dispositivos);
        Assert.Equal("codigo-1", dto.CodigoVinculacion);
        Assert.Equal("huella-de-codigo-1", guardada.HuellaCodigo);
        Assert.Equal(RestauranteId, guardada.RestauranteId);
        Assert.Equal(SucursalId, guardada.SucursalId);
        Assert.Equal("Barra", dto.Nombre);
        Assert.Equal(58, dto.Ancho);
        Assert.Equal(Ambas, dto.Estaciones);
        Assert.Equal(guardada.Id, dto.Id);
        Assert.Equal(1, _repo.GuardadosLlamados);
    }

    [Theory(DisplayName = "021/RF-03: nombre vacío o de 61 caracteres, ancho 70, estaciones vacías o desconocidas → ValidationException con el campo")]
    [InlineData("", 58, "Cocina", "nombre")]
    [InlineData("   ", 58, "Cocina", "nombre")]
    [InlineData("#61", 58, "Cocina", "nombre")]
    [InlineData("Barra", 70, "Cocina", "ancho")]
    [InlineData("Barra", 58, "", "estaciones")]
    [InlineData("Barra", 58, "Barra", "estaciones")]
    public async Task DatosInvalidosLanzanValidationException(string nombre, int ancho, string estaciones, string campo)
    {
        if (nombre == "#61") nombre = new string('a', 61);
        string[] lista = estaciones.Length == 0 ? [] : [estaciones];

        var crear = await new CrearImpresoraValidator()
            .ValidateAsync(new CrearImpresoraCommand(nombre, ancho, lista));
        var editar = await new EditarImpresoraValidator()
            .ValidateAsync(new EditarImpresoraCommand(Guid.NewGuid(), nombre, ancho, lista));

        Assert.Equal([campo], crear.Errors.Select(e => e.PropertyName).Distinct());
        Assert.Equal([campo], editar.Errors.Select(e => e.PropertyName).Distinct());
    }

    [Fact(DisplayName = "021/RF-03: datos válidos (60 caracteres, ancho omitido) no producen errores")]
    public async Task DatosValidosPasan()
    {
        var r = await new CrearImpresoraValidator()
            .ValidateAsync(new CrearImpresoraCommand(new string('a', 60), null, ["cocina"]));

        Assert.True(r.IsValid);
    }

    [Fact(DisplayName = "021/RF-03: un nombre repetido entre activas (otras mayúsculas) → ConflictoException con el mensaje exacto; el de una dada de baja se permite")]
    public async Task NombreRepetidoEntreActivas()
    {
        Sembrar("Barra");
        Sembrar("Vieja").DarDeBaja(_reloj.Ahora);

        var ex = await Assert.ThrowsAsync<ConflictoException>(() => Crear().Handle(
            new CrearImpresoraCommand("BARRA", 58, ["Cocina"]), CancellationToken.None));
        Assert.Equal("Ya existe una impresora con ese nombre en la sucursal.", ex.Message);
        Assert.Equal(2, _repo.Dispositivos.Count);

        var dto = await Crear().Handle(new CrearImpresoraCommand("vieja", 58, ["Cocina"]), CancellationToken.None);
        Assert.Equal("vieja", dto.Nombre);
    }

    [Fact(DisplayName = "021/RF-04: editar cambia datos, conserva la huella y permite conservar su propio nombre")]
    public async Task EditarConservaHuellaYPermiteMismoNombre()
    {
        var d = Sembrar("Barra", huella: "h-original");
        Sembrar("Otra");
        var handler = new EditarImpresoraHandler(_repo);

        var dto = await handler.Handle(
            new EditarImpresoraCommand(d.Id, "BARRA", 58, ["Mostrador"]), CancellationToken.None);

        Assert.Equal("BARRA", dto.Nombre);
        Assert.Equal(58, dto.Ancho);
        Assert.Equal(["Mostrador"], dto.Estaciones);
        Assert.Equal("h-original", d.HuellaCodigo);
        Assert.Equal(1, _repo.GuardadosLlamados);

        await Assert.ThrowsAsync<ConflictoException>(() => handler.Handle(
            new EditarImpresoraCommand(d.Id, "otra", 58, ["Cocina"]), CancellationToken.None));
    }

    [Fact(DisplayName = "021/RF-05: regenerar cambia la huella y devuelve el código nuevo")]
    public async Task RegenerarCambiaHuella()
    {
        var d = Sembrar("Barra", huella: "h-vieja");

        var dto = await new RegenerarCodigoImpresoraHandler(_repo, _generador).Handle(
            new RegenerarCodigoImpresoraCommand(d.Id), CancellationToken.None);

        Assert.Equal("codigo-1", dto.CodigoVinculacion);
        Assert.Equal("huella-de-codigo-1", d.HuellaCodigo);
        Assert.Equal(d.Id, dto.Id);
        Assert.Equal(1, _repo.GuardadosLlamados);
    }

    [Fact(DisplayName = "021/RF-06: dar de baja marca EliminadaEn; editar, regenerar o dar de baja una inexistente → NoEncontradoException")]
    public async Task BajaYNoEncontrada()
    {
        var d = Sembrar("Barra");
        await new DarDeBajaImpresoraHandler(_repo, _reloj).Handle(new DarDeBajaImpresoraCommand(d.Id), CancellationToken.None);
        Assert.Equal(_reloj.Ahora, d.EliminadaEn);

        var inexistente = Guid.NewGuid();
        await Assert.ThrowsAsync<NoEncontradoException>(() => new EditarImpresoraHandler(_repo).Handle(
            new EditarImpresoraCommand(inexistente, "X", 58, ["Cocina"]), CancellationToken.None));
        await Assert.ThrowsAsync<NoEncontradoException>(() => new RegenerarCodigoImpresoraHandler(_repo, _generador).Handle(
            new RegenerarCodigoImpresoraCommand(inexistente), CancellationToken.None));
        await Assert.ThrowsAsync<NoEncontradoException>(() => new DarDeBajaImpresoraHandler(_repo, _reloj).Handle(
            new DarDeBajaImpresoraCommand(inexistente), CancellationToken.None));
        await Assert.ThrowsAsync<NoEncontradoException>(() => new DarDeBajaImpresoraHandler(_repo, _reloj).Handle(
            new DarDeBajaImpresoraCommand(d.Id), CancellationToken.None));
    }

    [Fact(DisplayName = "021/RF-05: el texto de ImpresoraConCodigoDto no incluye el código de vinculación")]
    public void ToString_de_ImpresoraConCodigoDto_omite_el_codigo()
    {
        var d = Sembrar("Barra");
        var dto = ImpresoraConCodigoDto.Desde(d, "codigo-secreto-123");

        var texto = dto.ToString();

        Assert.DoesNotContain("codigo-secreto-123", texto);
        Assert.Contains("Barra", texto);
        Assert.Equal("codigo-secreto-123", dto.CodigoVinculacion);
    }
}
