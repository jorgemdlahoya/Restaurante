using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Disponibilidad.CambiarDisponibilidadPlatillo;
using Restaurante.Application.Features.Disponibilidad.CambiarDisponibilidadVariante;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Tests.Features.Disponibilidad;

public class CambiarDisponibilidadTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private static readonly Guid Centro = Guid.NewGuid();
    private static readonly Guid Norte = Guid.NewGuid();
    private static readonly Guid UsuarioId = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly ContextoRestauranteFalso _restaurante = new(RestauranteId);
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly DisponibilidadRepositoryEnMemoria _disponibilidad;
    private readonly Platillo _tacos;
    private readonly Variante _chica;
    private readonly Variante _grande;

    public CambiarDisponibilidadTests()
    {
        _platillos = new(_restaurante);
        _variantes = new(_restaurante);
        _disponibilidad = new(new(_restaurante), _platillos, _variantes, _restaurante, new ContextoSucursalFalso(Centro));
        var categoriaId = Guid.NewGuid();
        _tacos = Platillo.Crear(
            RestauranteId, categoriaId, new DatosPlatillo("Tacos", null, null, 1, []), Ahora);
        _platillos.Platillos.Add(_tacos);
        _grande = Variante.Crear(RestauranteId, _tacos.Id, new DatosVariante("Grande", 80m, null), Ahora);
        _chica = Variante.Crear(RestauranteId, _tacos.Id, new DatosVariante("Chica", 50m, null), Ahora);
        _variantes.Variantes.AddRange([_grande, _chica]);
    }

    private CambiarDisponibilidadPlatilloHandler HandlerPlatillo() => new(
        _platillos, _variantes, _disponibilidad, new UsuarioActualFalso(UsuarioId), _restaurante,
        new ContextoSucursalFalso(Centro), new RelojFijo(Ahora));

    private CambiarDisponibilidadVarianteHandler HandlerVariante() => new(
        _platillos, _variantes, _disponibilidad, new UsuarioActualFalso(UsuarioId), _restaurante,
        new ContextoSucursalFalso(Centro), new RelojFijo(Ahora));

    [Fact(DisplayName = "010/RF-02: agotar y volver a disponible un platillo en la sucursal")]
    public async Task Agota_y_vuelve_a_disponible_un_platillo()
    {
        var agotado = await HandlerPlatillo().Handle(
            new CambiarDisponibilidadPlatilloCommand(_tacos.Id, true), CancellationToken.None);

        Assert.True(agotado.Agotado);
        Assert.Equal(_tacos.Id, agotado.Id);
        var marca = Assert.Single(_disponibilidad.PlatillosAgotados);
        Assert.Equal(RestauranteId, marca.RestauranteId);
        Assert.Equal(Centro, marca.SucursalId);
        Assert.Equal(_tacos.Id, marca.PlatilloId);
        Assert.Equal(UsuarioId, marca.MarcadoPor);
        Assert.Equal(Ahora, marca.MarcadoEn);
        Assert.Equal(1, _disponibilidad.GuardadosLlamados);

        var disponible = await HandlerPlatillo().Handle(
            new CambiarDisponibilidadPlatilloCommand(_tacos.Id, false), CancellationToken.None);

        Assert.False(disponible.Agotado);
        Assert.Empty(_disponibilidad.PlatillosAgotados);
        Assert.Equal(2, _disponibilidad.GuardadosLlamados);
    }

    [Fact(DisplayName = "010/RF-02: la respuesta del platillo lleva sus variantes activas con su agotada")]
    public async Task La_respuesta_lleva_las_variantes_activas()
    {
        var inactiva = Variante.Crear(RestauranteId, _tacos.Id, new DatosVariante("Inactiva", 10m, null), Ahora);
        inactiva.Desactivar();
        _variantes.Variantes.Add(inactiva);
        _disponibilidad.Agregar(VarianteAgotada.Crear(RestauranteId, Centro, _grande.Id, UsuarioId, Ahora));

        var resultado = await HandlerPlatillo().Handle(
            new CambiarDisponibilidadPlatilloCommand(_tacos.Id, true), CancellationToken.None);

        Assert.Equal(["Chica", "Grande"], resultado.Variantes.Select(v => v.Nombre));
        Assert.Equal([false, true], resultado.Variantes.Select(v => v.Agotada));
    }

    [Fact(DisplayName = "010/RF-02: marcar agotado dos veces responde 200 y deja una sola marca")]
    public async Task Marcar_agotado_dos_veces_deja_una_sola_marca()
    {
        await HandlerPlatillo().Handle(new CambiarDisponibilidadPlatilloCommand(_tacos.Id, true), CancellationToken.None);
        var guardadosTrasLaPrimera = _disponibilidad.GuardadosLlamados;

        var segunda = await HandlerPlatillo().Handle(
            new CambiarDisponibilidadPlatilloCommand(_tacos.Id, true), CancellationToken.None);

        Assert.True(segunda.Agotado);
        Assert.Single(_disponibilidad.PlatillosAgotados);
        Assert.Equal(guardadosTrasLaPrimera, _disponibilidad.GuardadosLlamados);
    }

    [Fact(DisplayName = "010/RF-02: marcar disponible algo disponible no falla")]
    public async Task Marcar_disponible_algo_disponible_no_falla()
    {
        var resultado = await HandlerPlatillo().Handle(
            new CambiarDisponibilidadPlatilloCommand(_tacos.Id, false), CancellationToken.None);

        Assert.False(resultado.Agotado);
        Assert.Empty(_disponibilidad.PlatillosAgotados);
        Assert.Equal(0, _disponibilidad.GuardadosLlamados);
    }

    [Fact(DisplayName = "010/RF-02: un platillo inactivo se puede marcar agotado")]
    public async Task Un_platillo_inactivo_se_puede_marcar()
    {
        _tacos.Desactivar();

        var resultado = await HandlerPlatillo().Handle(
            new CambiarDisponibilidadPlatilloCommand(_tacos.Id, true), CancellationToken.None);

        Assert.True(resultado.Agotado);
    }

    [Fact(DisplayName = "010/RF-02: la marca de otra sucursal no cuenta al marcar")]
    public async Task La_marca_de_otra_sucursal_no_cuenta()
    {
        _disponibilidad.Agregar(PlatilloAgotado.Crear(RestauranteId, Norte, _tacos.Id, UsuarioId, Ahora));

        await HandlerPlatillo().Handle(new CambiarDisponibilidadPlatilloCommand(_tacos.Id, true), CancellationToken.None);

        Assert.Equal(2, _disponibilidad.PlatillosAgotados.Count);
        Assert.Contains(_disponibilidad.PlatillosAgotados, m => m.SucursalId == Centro);
        Assert.Contains(_disponibilidad.PlatillosAgotados, m => m.SucursalId == Norte);
    }

    [Fact(DisplayName = "010/RF-03: agotar y volver a disponible una variante")]
    public async Task Agota_y_vuelve_a_disponible_una_variante()
    {
        var agotada = await HandlerVariante().Handle(
            new CambiarDisponibilidadVarianteCommand(_chica.Id, true), CancellationToken.None);

        Assert.Equal(_chica.Id, agotada.Id);
        Assert.True(agotada.Agotada);
        var marca = Assert.Single(_disponibilidad.VariantesAgotadas);
        Assert.Equal(Centro, marca.SucursalId);
        Assert.Equal(_chica.Id, marca.VarianteId);
        Assert.Equal(UsuarioId, marca.MarcadoPor);
        Assert.Equal(Ahora, marca.MarcadoEn);

        var disponible = await HandlerVariante().Handle(
            new CambiarDisponibilidadVarianteCommand(_chica.Id, false), CancellationToken.None);

        Assert.False(disponible.Agotada);
        Assert.Empty(_disponibilidad.VariantesAgotadas);
    }

    [Fact(DisplayName = "010/RF-03: marcar agotada dos veces deja una sola marca y disponible algo disponible no falla")]
    public async Task Variante_es_idempotente()
    {
        await HandlerVariante().Handle(new CambiarDisponibilidadVarianteCommand(_chica.Id, true), CancellationToken.None);
        var guardados = _disponibilidad.GuardadosLlamados;

        var segunda = await HandlerVariante().Handle(
            new CambiarDisponibilidadVarianteCommand(_chica.Id, true), CancellationToken.None);
        var otra = await HandlerVariante().Handle(
            new CambiarDisponibilidadVarianteCommand(_grande.Id, false), CancellationToken.None);

        Assert.True(segunda.Agotada);
        Assert.False(otra.Agotada);
        Assert.Single(_disponibilidad.VariantesAgotadas);
        Assert.Equal(guardados, _disponibilidad.GuardadosLlamados);
    }

    [Fact(DisplayName = "010/RF-04: el platillo o la variante inexistentes o eliminados lanzan no encontrado")]
    public async Task Destinos_no_disponibles_lanzan_no_encontrado()
    {
        var eliminado = Platillo.Crear(
            RestauranteId, Guid.NewGuid(), new DatosPlatillo("Borrado", null, null, 1, []), Ahora);
        eliminado.Eliminar(Ahora);
        _platillos.Platillos.Add(eliminado);
        var huerfana = Variante.Crear(RestauranteId, eliminado.Id, new DatosVariante("Huérfana", 1m, null), Ahora);
        _variantes.Variantes.Add(huerfana);

        var p1 = await Assert.ThrowsAsync<NoEncontradoException>(() => HandlerPlatillo().Handle(
            new CambiarDisponibilidadPlatilloCommand(Guid.NewGuid(), true), CancellationToken.None));
        var p2 = await Assert.ThrowsAsync<NoEncontradoException>(() => HandlerPlatillo().Handle(
            new CambiarDisponibilidadPlatilloCommand(eliminado.Id, true), CancellationToken.None));
        var v1 = await Assert.ThrowsAsync<NoEncontradoException>(() => HandlerVariante().Handle(
            new CambiarDisponibilidadVarianteCommand(Guid.NewGuid(), true), CancellationToken.None));
        var v2 = await Assert.ThrowsAsync<NoEncontradoException>(() => HandlerVariante().Handle(
            new CambiarDisponibilidadVarianteCommand(huerfana.Id, true), CancellationToken.None));

        Assert.Equal("Platillo no encontrado", p1.Message);
        Assert.Equal("Platillo no encontrado", p2.Message);
        Assert.Equal("Variante no encontrada", v1.Message);
        Assert.Equal("Variante no encontrada", v2.Message);
        Assert.Empty(_disponibilidad.PlatillosAgotados);
        Assert.Empty(_disponibilidad.VariantesAgotadas);
    }

    [Fact(DisplayName = "010/RF-04: el estado es obligatorio en ambos comandos")]
    public void El_estado_es_obligatorio()
    {
        var platillo = new CambiarDisponibilidadPlatilloValidator()
            .Validate(new CambiarDisponibilidadPlatilloCommand(_tacos.Id, null));
        var variante = new CambiarDisponibilidadVarianteValidator()
            .Validate(new CambiarDisponibilidadVarianteCommand(_chica.Id, null));

        var errorPlatillo = Assert.Single(platillo.Errors);
        Assert.Equal("Agotado", errorPlatillo.PropertyName);
        Assert.Equal("El estado es obligatorio", errorPlatillo.ErrorMessage);
        var errorVariante = Assert.Single(variante.Errors);
        Assert.Equal("Agotada", errorVariante.PropertyName);
        Assert.Equal("El estado es obligatorio", errorVariante.ErrorMessage);
        Assert.True(new CambiarDisponibilidadPlatilloValidator()
            .Validate(new CambiarDisponibilidadPlatilloCommand(_tacos.Id, false)).IsValid);
    }
}
