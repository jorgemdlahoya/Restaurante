using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Tests.Infraestructura;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.WebApi.Tests.Disponibilidad;

[Collection(ColeccionApi.Nombre)]
public sealed class DisponibilidadEndpointsTests : IDisposable
{
    private readonly FabricaApi _fabrica = new();
    private readonly RestauranteEntidad _restaurante;
    private readonly Sucursal _centro;
    private readonly Sucursal _norte;
    private readonly Platillo _tacos;
    private readonly Variante _chica;

    public DisponibilidadEndpointsTests()
    {
        _restaurante = _fabrica.SembrarRestaurante("La Esquina", "la-esquina");
        _centro = _fabrica.SembrarSucursal(_restaurante.Id, "centro", "Centro", "C");
        _norte = _fabrica.SembrarSucursal(_restaurante.Id, "norte", "Norte", "N");

        var categoria = Categoria.Crear(_restaurante.Id, new DatosCategoria("Antojitos", null, 1), DateTimeOffset.UtcNow);
        _fabrica.Categorias.Categorias.Add(categoria);
        _tacos = Platillo.Crear(
            _restaurante.Id, categoria.Id, new DatosPlatillo("Tacos", null, null, 1, []), DateTimeOffset.UtcNow);
        _fabrica.Platillos.Platillos.Add(_tacos);
        _chica = Variante.Crear(_restaurante.Id, _tacos.Id, new DatosVariante("Chica", 50m, null), DateTimeOffset.UtcNow);
        _fabrica.Variantes.Variantes.Add(_chica);
    }

    public void Dispose() => _fabrica.Dispose();

    private HttpClient ClienteDe(Rol rol, params Sucursal[] sucursales)
    {
        var usuario = Usuario.Crear(
            _restaurante.Id, $"u-{Guid.NewGuid():N}", "sin-hash", rol,
            Usuario.CardinalidadValida(rol, 0) ? [] : sucursales.Select(s => s.Id).ToList(), DateTimeOffset.UtcNow);
        _fabrica.Usuarios.Agregar(usuario);
        var cliente = _fabrica.CreateClient();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", _fabrica.EmitirToken(rol, usuarioId: usuario.Id, restauranteId: _restaurante.Id));
        return cliente;
    }

    private static async Task<JsonElement> LeerAsync(HttpResponseMessage respuesta)
    {
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    [Fact(DisplayName = "010/RF-01: GET devuelve la disponibilidad de la sucursal de la ruta")]
    public async Task Devuelve_la_disponibilidad_de_la_sucursal_de_la_ruta()
    {
        _fabrica.Disponibilidad.Platillos.Add(
            PlatilloAgotado.Crear(_restaurante.Id, _centro.Id, _tacos.Id, Guid.NewGuid(), DateTimeOffset.UtcNow));
        var cliente = ClienteDe(Rol.AdministradorGeneral);

        var centro = await LeerAsync(await cliente.GetAsync("/api/r/la-esquina/s/centro/disponibilidad"));
        var norte = await LeerAsync(await cliente.GetAsync("/api/r/la-esquina/s/norte/disponibilidad"));

        var platilloCentro = centro.GetProperty("categorias")[0].GetProperty("platillos")[0];
        Assert.Equal(_tacos.Id, platilloCentro.GetProperty("id").GetGuid());
        Assert.True(platilloCentro.GetProperty("agotado").GetBoolean());
        Assert.False(platilloCentro.GetProperty("variantes")[0].GetProperty("agotada").GetBoolean());
        Assert.Equal(_chica.Id, platilloCentro.GetProperty("variantes")[0].GetProperty("id").GetGuid());
        var platilloNorte = norte.GetProperty("categorias")[0].GetProperty("platillos")[0];
        Assert.False(platilloNorte.GetProperty("agotado").GetBoolean());
    }

    [Theory(DisplayName = "010/RF-05: GET lo pueden consultar los cuatro roles de restaurante")]
    [InlineData(Rol.AdministradorGeneral)]
    [InlineData(Rol.AdministradorSucursal)]
    [InlineData(Rol.Cocinero)]
    [InlineData(Rol.Cajero)]
    public async Task Los_cuatro_roles_pueden_consultar(Rol rol)
    {
        var respuesta = await ClienteDe(rol, _centro).GetAsync("/api/r/la-esquina/s/centro/disponibilidad");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    [Fact(DisplayName = "010/RF-05: el personal de Centro recibe 404 en Norte")]
    public async Task Personal_de_centro_recibe_404_en_norte()
    {
        var respuesta = await ClienteDe(Rol.Cocinero, _centro).GetAsync("/api/r/la-esquina/s/norte/disponibilidad");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal("Sucursal no disponible", json.RootElement.GetProperty("title").GetString());
    }

    [Fact(DisplayName = "010/RNF-01: no se consulta la disponibilidad de una sucursal de otro restaurante")]
    public async Task No_consulta_sucursal_de_otro_restaurante()
    {
        var otro = _fabrica.SembrarRestaurante("Otro", "otro");
        _fabrica.SembrarSucursal(otro.Id, "ajena", "Ajena", "A");

        var respuesta = await ClienteDe(Rol.AdministradorGeneral)
            .GetAsync("/api/r/la-esquina/s/ajena/disponibilidad");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }
}
