using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Platillos;
using Restaurante.Application.Features.Variantes;
using Restaurante.Application.Features.Variantes.CrearVariante;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Tests.Features.Variantes;

public class CrearVarianteTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private readonly ContextoRestauranteFalso _contexto = new(RestauranteId);
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly RelojFijo _reloj = new();

    public CrearVarianteTests()
    {
        _platillos = new(_contexto);
        _variantes = new(_contexto);
    }

    private CrearVarianteHandler CrearHandler() =>
        new(_platillos, _variantes, new ComprobadorUnicidadVariante(_variantes), _reloj, _contexto);

    private Platillo SembrarPlatillo(Guid? restauranteId = null)
    {
        var platillo = Platillo.Crear(
            restauranteId ?? RestauranteId, Guid.NewGuid(), new DatosPlatillo("Agua", null, null, 1, []), _reloj.Ahora);
        _platillos.Agregar(platillo);
        return platillo;
    }

    private Variante SembrarVariante(
        Guid platilloId, string nombre, string? sku = null, Guid? restauranteId = null)
    {
        var variante = Variante.Crear(
            restauranteId ?? RestauranteId, platilloId, new DatosVariante(nombre, 10m, sku), _reloj.Ahora);
        _variantes.Agregar(variante);
        return variante;
    }

    private static CrearVarianteCommand Comando(Guid platilloId, string nombre, decimal precio, string? sku = null) =>
        new(platilloId, new DatosVarianteDto(nombre, precio, sku));

    [Fact(DisplayName = "007/RF-02: crea la variante activa en el platillo")]
    public async Task CreaVarianteActivaEnElPlatillo()
    {
        var platillo = SembrarPlatillo();

        var dto = await CrearHandler().Handle(Comando(platillo.Id, " 1 litro ", 45.5m, " agu-1l "), CancellationToken.None);

        var guardada = Assert.Single(_variantes.Variantes);
        Assert.Equal(RestauranteId, guardada.RestauranteId);
        Assert.Equal(platillo.Id, guardada.PlatilloId);
        Assert.True(guardada.Activa);
        Assert.Equal(_reloj.Ahora, guardada.CreadaEn);
        Assert.Equal(1, _variantes.GuardadosLlamados);
        Assert.Equal(VarianteDto.Desde(guardada), dto);
        Assert.Equal("1 litro", dto.Nombre);
        Assert.Equal(45.5m, dto.Precio);
        Assert.Equal("agu-1l", dto.Sku);
        Assert.True(dto.Activa);
    }

    [Fact(DisplayName = "007/RF-03: un SKU en blanco se guarda como ausente")]
    public async Task SkuEnBlancoSeGuardaComoAusente()
    {
        var platillo = SembrarPlatillo();

        var dto = await CrearHandler().Handle(Comando(platillo.Id, "Chico", 10m, "   "), CancellationToken.None);

        Assert.Null(dto.Sku);
        Assert.Null(Assert.Single(_variantes.Variantes).Sku);
    }

    [Fact(DisplayName = "007/RF-06: un platillo de otro restaurante lanza no encontrado")]
    public async Task PlatilloAjenoLanzaNoEncontrado()
    {
        var ajeno = SembrarPlatillo(Guid.NewGuid());

        var ex = await Assert.ThrowsAsync<NoEncontradoException>(() =>
            CrearHandler().Handle(Comando(ajeno.Id, "Chico", 10m), CancellationToken.None));

        Assert.Equal(MensajesPlatillo.NoEncontrado, ex.Message);
        Assert.Empty(_variantes.Variantes);
    }

    [Fact(DisplayName = "007/RF-04: nombre y SKU repetidos lanzan un solo conflicto con ambos campos")]
    public async Task RepetidosLanzanUnConflictoConAmbosCampos()
    {
        var platillo = SembrarPlatillo();
        SembrarVariante(platillo.Id, "1 Litro", "AGU-1L");

        var ex = await Assert.ThrowsAsync<ConflictoCamposException>(() =>
            CrearHandler().Handle(Comando(platillo.Id, " 1 LITRO ", 20m, "agu-1l"), CancellationToken.None));

        Assert.Equal([MensajesVariante.NombreRepetido], ex.Errores["nombre"]);
        Assert.Equal([MensajesVariante.SkuRepetido], ex.Errores["sku"]);
        Assert.Single(_variantes.Variantes);
        Assert.Equal(0, _variantes.GuardadosLlamados);
    }

    [Fact(DisplayName = "007/RF-04: el mismo nombre en otro platillo se acepta")]
    public async Task MismoNombreEnOtroPlatilloSeAcepta()
    {
        var uno = SembrarPlatillo();
        var otro = SembrarPlatillo();
        SembrarVariante(uno.Id, "Grande");

        await CrearHandler().Handle(Comando(otro.Id, "Grande", 20m), CancellationToken.None);

        Assert.Equal(2, _variantes.Variantes.Count);
    }

    [Fact(DisplayName = "007/RF-04: el mismo SKU en otro restaurante se acepta")]
    public async Task MismoSkuEnOtroRestauranteSeAcepta()
    {
        var platillo = SembrarPlatillo();
        SembrarVariante(Guid.NewGuid(), "Grande", "AGU-1L", Guid.NewGuid());

        await CrearHandler().Handle(Comando(platillo.Id, "Grande", 20m, "agu-1l"), CancellationToken.None);

        Assert.Equal(2, _variantes.Variantes.Count);
    }
}
