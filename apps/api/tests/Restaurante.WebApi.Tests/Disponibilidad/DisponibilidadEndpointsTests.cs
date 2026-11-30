using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Tests.Infraestructura;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.WebApi.Tests.Disponibilidad;

[Collection(ColeccionApi.Nombre)]
public sealed class DisponibilidadEndpointsTests : IDisposable
{
    private readonly RelojFijo _reloj = new(DateTimeOffset.UtcNow);
    private readonly FabricaApi _fabrica;
    private readonly RestauranteEntidad _restaurante;
    private readonly Sucursal _centro;
    private readonly Sucursal _norte;
    private readonly Platillo _tacos;
    private readonly Variante _chica;

    public DisponibilidadEndpointsTests()
    {
        _fabrica = new FabricaApi
        {
            AjustarServicios = servicios =>
            {
                servicios.RemoveAll<IReloj>();
                servicios.AddSingleton<IReloj>(_reloj);
            },
        };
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

    private static string RutaPlatillo(string sucursal, Guid id) =>
        $"/api/r/la-esquina/s/{sucursal}/disponibilidad/platillos/{id}";

    private static string RutaVariante(string sucursal, Guid id) =>
        $"/api/r/la-esquina/s/{sucursal}/disponibilidad/variantes/{id}";

    private static Task<HttpResponseMessage> PutJsonAsync(HttpClient cliente, string ruta, string json) =>
        cliente.PutAsync(ruta, new StringContent(json, Encoding.UTF8, "application/json"));

    private static bool AgotadoDe(JsonElement disponibilidad, Guid platilloId) =>
        disponibilidad.GetProperty("categorias").EnumerateArray()
            .SelectMany(c => c.GetProperty("platillos").EnumerateArray())
            .Single(p => p.GetProperty("id").GetGuid() == platilloId)
            .GetProperty("agotado").GetBoolean();

    [Fact(DisplayName = "010/RF-02: PUT agota y vuelve a disponible un platillo con sus variantes")]
    public async Task Put_agota_y_vuelve_a_disponible_un_platillo()
    {
        var cliente = ClienteDe(Rol.Cocinero, _centro);

        var agotar = await LeerAsync(await PutJsonAsync(cliente, RutaPlatillo("centro", _tacos.Id), """{"agotado":true}"""));

        Assert.Equal(_tacos.Id, agotar.GetProperty("id").GetGuid());
        Assert.True(agotar.GetProperty("agotado").GetBoolean());
        Assert.Equal(_chica.Id, agotar.GetProperty("variantes")[0].GetProperty("id").GetGuid());
        Assert.False(agotar.GetProperty("variantes")[0].GetProperty("agotada").GetBoolean());
        var marca = Assert.Single(_fabrica.Disponibilidad.Platillos);
        Assert.Equal(_centro.Id, marca.SucursalId);

        var volver = await LeerAsync(await PutJsonAsync(cliente, RutaPlatillo("centro", _tacos.Id), """{"agotado":false}"""));

        Assert.False(volver.GetProperty("agotado").GetBoolean());
        Assert.Empty(_fabrica.Disponibilidad.Platillos);
    }

    [Fact(DisplayName = "010/RF-02: marcar agotado dos veces responde 200 las dos y deja una sola marca")]
    public async Task Marcar_agotado_dos_veces_responde_200_y_una_marca()
    {
        var cliente = ClienteDe(Rol.Cocinero, _centro);

        var primera = await PutJsonAsync(cliente, RutaPlatillo("centro", _tacos.Id), """{"agotado":true}""");
        var segunda = await PutJsonAsync(cliente, RutaPlatillo("centro", _tacos.Id), """{"agotado":true}""");
        var disponible = await PutJsonAsync(cliente, RutaVariante("centro", _chica.Id), """{"agotada":false}""");

        Assert.Equal(HttpStatusCode.OK, primera.StatusCode);
        Assert.Equal(HttpStatusCode.OK, segunda.StatusCode);
        Assert.Equal(HttpStatusCode.OK, disponible.StatusCode);
        Assert.Single(_fabrica.Disponibilidad.Platillos);
    }

    [Fact(DisplayName = "010/RF-03: PUT agota y vuelve a disponible una variante")]
    public async Task Put_agota_y_vuelve_a_disponible_una_variante()
    {
        var cliente = ClienteDe(Rol.AdministradorSucursal, _centro);

        var agotar = await LeerAsync(await PutJsonAsync(cliente, RutaVariante("centro", _chica.Id), """{"agotada":true}"""));
        var repetir = await PutJsonAsync(cliente, RutaVariante("centro", _chica.Id), """{"agotada":true}""");

        Assert.Equal(_chica.Id, agotar.GetProperty("id").GetGuid());
        Assert.True(agotar.GetProperty("agotada").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, repetir.StatusCode);
        Assert.Single(_fabrica.Disponibilidad.Variantes);

        var volver = await LeerAsync(await PutJsonAsync(cliente, RutaVariante("centro", _chica.Id), """{"agotada":false}"""));

        Assert.False(volver.GetProperty("agotada").GetBoolean());
        Assert.Empty(_fabrica.Disponibilidad.Variantes);
    }

    [Theory(DisplayName = "010/RF-04: agotado o agotada ausente o no booleano da 400")]
    [InlineData("{}", "El estado es obligatorio")]
    [InlineData("""{"agotado":null}""", "El estado es obligatorio")]
    [InlineData("""{"agotado":"si"}""", "El cuerpo de la petición no es válido.")]
    [InlineData("""{"agotado":"true"}""", "El cuerpo de la petición no es válido.")]
    public async Task Estado_invalido_del_platillo_da_400(string cuerpo, string mensaje)
    {
        var respuesta = await PutJsonAsync(ClienteDe(Rol.Cocinero, _centro), RutaPlatillo("centro", _tacos.Id), cuerpo);

        await AfirmacionesHttp.AssertValidacionAsync(respuesta, "agotado", mensaje);
        Assert.Empty(_fabrica.Disponibilidad.Platillos);
    }

    [Theory(DisplayName = "010/RF-04: agotada ausente o no booleana da 400")]
    [InlineData("{}", "El estado es obligatorio")]
    [InlineData("""{"agotada":null}""", "El estado es obligatorio")]
    [InlineData("""{"agotada":"si"}""", "El cuerpo de la petición no es válido.")]
    [InlineData("""{"agotada":"true"}""", "El cuerpo de la petición no es válido.")]
    public async Task Estado_invalido_de_la_variante_da_400(string cuerpo, string mensaje)
    {
        var respuesta = await PutJsonAsync(ClienteDe(Rol.Cocinero, _centro), RutaVariante("centro", _chica.Id), cuerpo);

        await AfirmacionesHttp.AssertValidacionAsync(respuesta, "agotada", mensaje);
        Assert.Empty(_fabrica.Disponibilidad.Variantes);
    }

    [Theory(DisplayName = "010/RF-04: platillo o variante inexistentes, eliminados o de otro restaurante dan 404")]
    [InlineData("inexistente")]
    [InlineData("eliminado")]
    [InlineData("ajeno")]
    public async Task Destino_no_disponible_da_404(string caso)
    {
        var categoria = _fabrica.Categorias.Categorias.First();
        Guid platilloId;
        Guid varianteId;
        switch (caso)
        {
            case "eliminado":
            {
                var borrado = Platillo.Crear(
                    _restaurante.Id, categoria.Id, new DatosPlatillo("Borrado", null, null, 2, []), DateTimeOffset.UtcNow);
                _fabrica.Platillos.Platillos.Add(borrado);
                var huerfana = Variante.Crear(
                    _restaurante.Id, borrado.Id, new DatosVariante("Huérfana", 10m, null), DateTimeOffset.UtcNow);
                _fabrica.Variantes.Variantes.Add(huerfana);
                borrado.Eliminar(DateTimeOffset.UtcNow);
                var eliminada = Variante.Crear(
                    _restaurante.Id, _tacos.Id, new DatosVariante("Eliminada", 20m, null), DateTimeOffset.UtcNow);
                eliminada.Eliminar(DateTimeOffset.UtcNow);
                _fabrica.Variantes.Variantes.Add(eliminada);
                platilloId = borrado.Id;
                varianteId = huerfana.Id;
                break;
            }

            case "ajeno":
            {
                var otro = _fabrica.SembrarRestaurante("Otro", "otro");
                var platilloAjeno = Platillo.Crear(
                    otro.Id, Guid.NewGuid(), new DatosPlatillo("Ajeno", null, null, 1, []), DateTimeOffset.UtcNow);
                _fabrica.Platillos.Platillos.Add(platilloAjeno);
                var varianteAjena = Variante.Crear(
                    otro.Id, platilloAjeno.Id, new DatosVariante("Ajena", 10m, null), DateTimeOffset.UtcNow);
                _fabrica.Variantes.Variantes.Add(varianteAjena);
                platilloId = platilloAjeno.Id;
                varianteId = varianteAjena.Id;
                break;
            }

            default:
                platilloId = Guid.NewGuid();
                varianteId = Guid.NewGuid();
                break;
        }

        var cliente = ClienteDe(Rol.AdministradorGeneral);
        var platillo = await PutJsonAsync(cliente, RutaPlatillo("centro", platilloId), """{"agotado":true}""");
        var variante = await PutJsonAsync(cliente, RutaVariante("centro", varianteId), """{"agotada":true}""");

        foreach (var (respuesta, detalle) in new[]
                 {
                     (platillo, "Platillo no encontrado"),
                     (variante, "Variante no encontrada"),
                 })
        {
            Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
            using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
            Assert.Equal("No encontrado", json.RootElement.GetProperty("title").GetString());
            Assert.Equal(detalle, json.RootElement.GetProperty("detail").GetString());
        }

        Assert.Empty(_fabrica.Disponibilidad.Platillos);
        Assert.Empty(_fabrica.Disponibilidad.Variantes);
    }

    [Fact(DisplayName = "010/RF-05: el cajero recibe 403 en los PUT")]
    public async Task El_cajero_recibe_403_en_los_put()
    {
        var cajero = ClienteDe(Rol.Cajero, _centro);

        var platillo = await PutJsonAsync(cajero, RutaPlatillo("centro", _tacos.Id), """{"agotado":true}""");
        var variante = await PutJsonAsync(cajero, RutaVariante("centro", _chica.Id), """{"agotada":true}""");

        Assert.Equal(HttpStatusCode.Forbidden, platillo.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, variante.StatusCode);
        Assert.Empty(_fabrica.Disponibilidad.Platillos);
        Assert.Empty(_fabrica.Disponibilidad.Variantes);
    }

    [Theory(DisplayName = "010/RF-05: general, administrador de sucursal y cocinero pueden marcar")]
    [InlineData(Rol.AdministradorGeneral)]
    [InlineData(Rol.AdministradorSucursal)]
    [InlineData(Rol.Cocinero)]
    public async Task Los_roles_autorizados_pueden_marcar(Rol rol)
    {
        var cliente = ClienteDe(rol, _centro);

        var platillo = await PutJsonAsync(cliente, RutaPlatillo("centro", _tacos.Id), """{"agotado":true}""");
        var variante = await PutJsonAsync(cliente, RutaVariante("centro", _chica.Id), """{"agotada":true}""");

        Assert.Equal(HttpStatusCode.OK, platillo.StatusCode);
        Assert.Equal(HttpStatusCode.OK, variante.StatusCode);
    }

    [Fact(DisplayName = "010/RF-05: el cocinero de Centro recibe 404 en Norte")]
    public async Task El_cocinero_de_centro_recibe_404_en_norte()
    {
        var cocinero = ClienteDe(Rol.Cocinero, _centro);

        var platillo = await PutJsonAsync(cocinero, RutaPlatillo("norte", _tacos.Id), """{"agotado":true}""");
        var variante = await PutJsonAsync(cocinero, RutaVariante("norte", _chica.Id), """{"agotada":true}""");

        foreach (var respuesta in new[] { platillo, variante })
        {
            Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
            using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
            Assert.Equal("Sucursal no disponible", json.RootElement.GetProperty("title").GetString());
        }

        Assert.Empty(_fabrica.Disponibilidad.Platillos);
        Assert.Empty(_fabrica.Disponibilidad.Variantes);
    }

    [Fact(DisplayName = "010/RNF-01: agotar en Centro no agota en Norte")]
    public async Task Agotar_en_centro_no_agota_en_norte()
    {
        var cliente = ClienteDe(Rol.AdministradorGeneral);

        await PutJsonAsync(cliente, RutaPlatillo("centro", _tacos.Id), """{"agotado":true}""");
        await PutJsonAsync(cliente, RutaVariante("centro", _chica.Id), """{"agotada":true}""");
        var centro = await LeerAsync(await cliente.GetAsync("/api/r/la-esquina/s/centro/disponibilidad"));
        var norte = await LeerAsync(await cliente.GetAsync("/api/r/la-esquina/s/norte/disponibilidad"));

        Assert.True(AgotadoDe(centro, _tacos.Id));
        Assert.False(AgotadoDe(norte, _tacos.Id));
        var varianteNorte = norte.GetProperty("categorias")[0].GetProperty("platillos")[0].GetProperty("variantes")[0];
        Assert.False(varianteNorte.GetProperty("agotada").GetBoolean());
    }

    [Fact(DisplayName = "010/RF-07: eliminar un platillo borra sus marcas y las de sus variantes en todas las sucursales")]
    public async Task Eliminar_platillo_borra_sus_marcas_en_todas_las_sucursales()
    {
        var cliente = ClienteDe(Rol.AdministradorGeneral);
        await PutJsonAsync(cliente, RutaPlatillo("centro", _tacos.Id), """{"agotado":true}""");
        await PutJsonAsync(cliente, RutaPlatillo("norte", _tacos.Id), """{"agotado":true}""");
        await PutJsonAsync(cliente, RutaVariante("centro", _chica.Id), """{"agotada":true}""");
        await PutJsonAsync(cliente, RutaVariante("norte", _chica.Id), """{"agotada":true}""");
        Assert.Equal(2, _fabrica.Disponibilidad.Platillos.Count);
        Assert.Equal(2, _fabrica.Disponibilidad.Variantes.Count);

        var respuesta = await cliente.DeleteAsync($"/api/r/la-esquina/platillos/{_tacos.Id}");

        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
        Assert.Empty(_fabrica.Disponibilidad.Platillos);
        Assert.Empty(_fabrica.Disponibilidad.Variantes);
    }

    [Fact(DisplayName = "010/RF-07: eliminar una variante borra sus marcas")]
    public async Task Eliminar_variante_borra_sus_marcas()
    {
        var grande = Variante.Crear(_restaurante.Id, _tacos.Id, new DatosVariante("Grande", 80m, null), DateTimeOffset.UtcNow);
        _fabrica.Variantes.Variantes.Add(grande);
        var cliente = ClienteDe(Rol.AdministradorGeneral);
        await PutJsonAsync(cliente, RutaVariante("centro", _chica.Id), """{"agotada":true}""");
        await PutJsonAsync(cliente, RutaVariante("norte", _chica.Id), """{"agotada":true}""");
        await PutJsonAsync(cliente, RutaVariante("centro", grande.Id), """{"agotada":true}""");

        var respuesta = await cliente.DeleteAsync($"/api/r/la-esquina/variantes/{_chica.Id}");

        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
        Assert.Equal(grande.Id, Assert.Single(_fabrica.Disponibilidad.Variantes).VarianteId);
    }

    [Fact(DisplayName = "010/RF-08: lo agotado sigue agotado al día siguiente")]
    public async Task Lo_agotado_sigue_agotado_al_dia_siguiente()
    {
        var cliente = ClienteDe(Rol.AdministradorGeneral);
        await PutJsonAsync(cliente, RutaPlatillo("centro", _tacos.Id), """{"agotado":true}""");

        _reloj.Ahora = _reloj.Ahora.AddDays(1);
        var manana = await LeerAsync(await cliente.GetAsync("/api/r/la-esquina/s/centro/disponibilidad"));

        Assert.True(AgotadoDe(manana, _tacos.Id));
    }
}
