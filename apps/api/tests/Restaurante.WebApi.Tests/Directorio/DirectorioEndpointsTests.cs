using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Sucursales;
using Restaurante.WebApi.Tests.Infraestructura;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.WebApi.Tests.Directorio;

[Collection(ColeccionApi.Nombre)]
public sealed class DirectorioEndpointsTests : IDisposable
{
    // 2026-11-24 (martes) 18:00Z = 12:00 en Ciudad de México (UTC-6).
    private static readonly DateTimeOffset Ahora = new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero);

    private readonly RelojFijo _reloj = new(Ahora);
    private readonly FabricaApi _fabrica;
    private readonly RestauranteEntidad _a;

    public DirectorioEndpointsTests()
    {
        _fabrica = new FabricaApi
        {
            AjustarServicios = servicios =>
            {
                servicios.RemoveAll<IReloj>();
                servicios.AddSingleton<IReloj>(_reloj);
            },
        };
        _a = _fabrica.SembrarRestaurante("Resto A", "resto-a");
    }

    public void Dispose() => _fabrica.Dispose();

    private Sucursal Sembrar(
        RestauranteEntidad restaurante, string nombre, string slug, string whatsApp, string prefijo, params (DiaSemana Dia, string Apertura, string Cierre)[] abiertos)
    {
        var sucursal = Sucursal.Crear(
            restaurante.Id,
            slug,
            new DatosSucursal(nombre, "Calle 1 " + nombre, "+525500000000", whatsApp, "123456789", prefijo, ZonasHorarias.PorDefecto),
            Ahora);
        _fabrica.Sucursales.Sucursales.Add(sucursal);
        _fabrica.Sucursales.Horarios.AddRange(
            Enum.GetValues<DiaSemana>().Select(d =>
            {
                var turno = abiertos.Where(a => a.Dia == d).ToList();
                return turno.Count == 0
                    ? HorarioDia.Crear(restaurante.Id, sucursal.Id, d, null, null)
                    : HorarioDia.Crear(restaurante.Id, sucursal.Id, d, TimeOnly.Parse(turno[0].Apertura), TimeOnly.Parse(turno[0].Cierre));
            }));
        return sucursal;
    }

    private async Task<JsonElement> DirectorioAsync(string slug = "resto-a")
    {
        var respuesta = await _fabrica.CreateClient().GetAsync($"/api/r/{slug}/directorio");
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    [Fact(DisplayName = "008/RF-01: el directorio sin sesión lista las activas por nombre")]
    public async Task Lista_activas_por_nombre_sin_sesion()
    {
        Sembrar(_a, "Norte", "norte", "+525511111111", "N", (DiaSemana.Martes, "09:00", "18:00"));
        Sembrar(_a, "Centro", "centro", "+525522222222", "C", (DiaSemana.Martes, "09:00", "18:00"));
        Sembrar(_a, "Sur", "sur", "+525533333333", "S", (DiaSemana.Martes, "09:00", "18:00")).Desactivar();

        var cliente = _fabrica.CreateClient();
        Assert.Null(cliente.DefaultRequestHeaders.Authorization);
        var respuesta = await cliente.GetAsync("/api/r/resto-a/directorio");
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());

        var lista = json.RootElement.EnumerateArray().ToList();
        Assert.Equal(["Centro", "Norte"], lista.Select(e => e.GetProperty("nombre").GetString()));
        var centro = lista[0];
        Assert.Equal("centro", centro.GetProperty("slug").GetString());
        Assert.Equal("Calle 1 Centro", centro.GetProperty("direccion").GetString());
        Assert.Equal("+525522222222", centro.GetProperty("whatsApp").GetString());
        Assert.True(centro.GetProperty("abierta").GetBoolean());
        Assert.True(centro.GetProperty("aceptaPedidos").GetBoolean());
        Assert.Equal("Abierto", centro.GetProperty("estado").GetString());
    }

    [Fact(DisplayName = "008/RF-02: cada sucursal trae su estado con su propio horario")]
    public async Task Cada_sucursal_con_su_horario()
    {
        Sembrar(_a, "Centro", "centro", "+525522222222", "C", (DiaSemana.Martes, "09:00", "18:00"));
        Sembrar(_a, "Norte", "norte", "+525511111111", "N", (DiaSemana.Miercoles, "09:00", "18:00"));

        var lista = (await DirectorioAsync()).EnumerateArray().ToList();

        Assert.Equal("Centro", lista[0].GetProperty("nombre").GetString());
        Assert.True(lista[0].GetProperty("abierta").GetBoolean());
        Assert.Equal("Abierto", lista[0].GetProperty("estado").GetString());
        Assert.Equal("Norte", lista[1].GetProperty("nombre").GetString());
        Assert.False(lista[1].GetProperty("abierta").GetBoolean());
        Assert.Equal("Cerrado · abre mañana a las 09:00", lista[1].GetProperty("estado").GetString());
    }

    [Fact(DisplayName = "008/RF-02: un cierre de una sucursal no cierra a otra")]
    public async Task Cierre_de_una_sucursal_no_cierra_a_otra()
    {
        var centro = Sembrar(_a, "Centro", "centro", "+525522222222", "C", (DiaSemana.Martes, "09:00", "18:00"));
        Sembrar(_a, "Norte", "norte", "+525511111111", "N", (DiaSemana.Martes, "09:00", "18:00"));
        _fabrica.Cierres.Cierres.Add(CierreTemporal.Crear(_a.Id, centro.Id, Ahora.AddHours(-1), Ahora.AddDays(1), null, Ahora.AddDays(-1)));

        var lista = (await DirectorioAsync()).EnumerateArray().ToList();

        Assert.Equal("Centro", lista[0].GetProperty("nombre").GetString());
        Assert.False(lista[0].GetProperty("abierta").GetBoolean());
        Assert.Equal("Norte", lista[1].GetProperty("nombre").GetString());
        Assert.True(lista[1].GetProperty("abierta").GetBoolean());
        Assert.Equal("Abierto", lista[1].GetProperty("estado").GetString());
    }

    [Fact(DisplayName = "008/RF-02: un turno que cruza la medianoche está abierto de madrugada")]
    public async Task Turno_que_cruza_medianoche_abierto_de_madrugada()
    {
        // Martes 01:00 en Ciudad de México = 07:00Z; el turno del lunes va de 18:00 a 02:00.
        _reloj.Ahora = new DateTimeOffset(2026, 11, 24, 7, 0, 0, TimeSpan.Zero);
        Sembrar(_a, "Centro", "centro", "+525522222222", "C", (DiaSemana.Lunes, "18:00", "02:00"));

        var lista = (await DirectorioAsync()).EnumerateArray().ToList();

        Assert.True(lista[0].GetProperty("abierta").GetBoolean());
        Assert.Equal("Abierto", lista[0].GetProperty("estado").GetString());
    }

    [Fact(DisplayName = "008/RF-02: sin apertura en 14 días dice Cerrado por el momento")]
    public async Task Sin_apertura_en_14_dias()
    {
        Sembrar(_a, "Centro", "centro", "+525522222222", "C");

        var lista = (await DirectorioAsync()).EnumerateArray().ToList();

        Assert.False(lista[0].GetProperty("abierta").GetBoolean());
        Assert.Equal("Cerrado por el momento", lista[0].GetProperty("estado").GetString());
    }

    [Fact(DisplayName = "008/RF-03: no expone datos internos")]
    public async Task No_expone_datos_internos()
    {
        Sembrar(_a, "Centro", "centro", "+525522222222", "C", (DiaSemana.Martes, "09:00", "18:00"));

        var elemento = (await DirectorioAsync()).EnumerateArray().Single();

        Assert.Equal(
            ["abierta", "aceptaPedidos", "direccion", "estado", "nombre", "slug", "whatsApp"],
            elemento.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal));
    }

    [Fact(DisplayName = "008/RF-01: el directorio de A no muestra sucursales de B")]
    public async Task Aislado_por_restaurante()
    {
        var b = _fabrica.SembrarRestaurante("Resto B", "resto-b");
        Sembrar(_a, "Centro", "centro", "+525522222222", "C", (DiaSemana.Martes, "09:00", "18:00"));
        Sembrar(b, "Bahia", "bahia", "+525544444444", "B", (DiaSemana.Martes, "09:00", "18:00"));

        var deA = (await DirectorioAsync("resto-a")).EnumerateArray().Select(e => e.GetProperty("nombre").GetString());
        var deB = (await DirectorioAsync("resto-b")).EnumerateArray().Select(e => e.GetProperty("nombre").GetString());

        Assert.Equal(["Centro"], deA);
        Assert.Equal(["Bahia"], deB);
    }

    [Theory(DisplayName = "008/RF-04: restaurante inexistente o inactivo da 404 Restaurante no disponible")]
    [InlineData("fantasma")]
    [InlineData("apagado")]
    public async Task Restaurante_no_disponible_404(string slug)
    {
        _fabrica.SembrarRestaurante("Apagado", "apagado", activo: false);

        var respuesta = await _fabrica.CreateClient().GetAsync($"/api/r/{slug}/directorio");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal("Restaurante no disponible", json.RootElement.GetProperty("title").GetString());
    }

    [Fact(DisplayName = "008/RF-01: sin sucursales activas devuelve una lista vacía")]
    public async Task Sin_activas_lista_vacia()
    {
        Sembrar(_a, "Sur", "sur", "+525533333333", "S", (DiaSemana.Martes, "09:00", "18:00")).Desactivar();

        var json = await DirectorioAsync();

        Assert.Equal(JsonValueKind.Array, json.ValueKind);
        Assert.Empty(json.EnumerateArray());
    }
}
