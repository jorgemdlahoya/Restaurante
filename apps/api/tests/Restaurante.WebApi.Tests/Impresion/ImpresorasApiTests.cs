using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Tests.Infraestructura;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.WebApi.Tests.Impresion;

[Collection(ColeccionApi.Nombre)]
public sealed class ImpresorasApiTests : IDisposable
{
    private const string Ruta = "/api/r/la-esquina/s/centro/impresoras";

    private readonly FabricaApi _fabrica = new();
    private readonly RestauranteEntidad _restaurante;
    private readonly Sucursal _centro;
    private readonly Sucursal _norte;

    public ImpresorasApiTests()
    {
        _restaurante = _fabrica.SembrarRestaurante("La Esquina", "la-esquina");
        _centro = _fabrica.SembrarSucursal(_restaurante.Id, "centro", "Centro", "C");
        _norte = _fabrica.SembrarSucursal(_restaurante.Id, "norte", "Norte", "N");
    }

    public void Dispose() => _fabrica.Dispose();

    private HttpClient ClienteDe(Rol rol, RestauranteEntidad? restaurante = null, params Sucursal[] sucursales)
    {
        var propio = restaurante ?? _restaurante;
        var usuario = Usuario.Crear(
            propio.Id, $"u-{Guid.NewGuid():N}", "sin-hash", rol,
            Usuario.CardinalidadValida(rol, 0) ? [] : sucursales.Select(s => s.Id).ToList(), DateTimeOffset.UtcNow);
        _fabrica.Usuarios.Agregar(usuario);
        var cliente = _fabrica.CreateClient();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", _fabrica.EmitirToken(rol, usuarioId: usuario.Id, restauranteId: propio.Id));
        return cliente;
    }

    private HttpClient Admin() => ClienteDe(Rol.AdministradorGeneral);

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    private static async Task<JsonElement> LeerAsync(HttpResponseMessage respuesta)
    {
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    private static string Cuerpo(string nombre = "Barra", int ancho = 58, string estaciones = "\"Cocina\"") =>
        $$"""{ "nombre": "{{nombre}}", "ancho": {{ancho}}, "estaciones": [{{estaciones}}] }""";

    private static async Task<JsonElement> CrearAsync(HttpClient cliente, string ruta, string cuerpo)
    {
        var respuesta = await cliente.PostAsync(ruta, Json(cuerpo));
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return await LeerAsync(respuesta);
    }

    [Fact(DisplayName = "021/RF-01: GET responde 200 con las impresoras de la sucursal")]
    public async Task Get_lista_las_impresoras_de_la_sucursal()
    {
        var cliente = Admin();
        await CrearAsync(cliente, Ruta, Cuerpo("Zeta", 80, "\"Cocina\",\"Mostrador\""));
        await CrearAsync(cliente, Ruta, Cuerpo("alfa", 58, "\"Mostrador\""));
        await CrearAsync(cliente, "/api/r/la-esquina/s/norte/impresoras", Cuerpo("Otra"));

        var respuesta = await cliente.GetAsync(Ruta);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var lista = await LeerAsync(respuesta);
        Assert.Equal(["alfa", "Zeta"], lista.EnumerateArray().Select(e => e.GetProperty("nombre").GetString()));
        var zeta = lista[1];
        Assert.Equal(80, zeta.GetProperty("ancho").GetInt32());
        Assert.Equal(["Mostrador", "Cocina"], zeta.GetProperty("estaciones").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact(DisplayName = "021/RF-02: POST responde 201 con codigoVinculacion y Location")]
    public async Task Post_crea_y_devuelve_el_codigo()
    {
        var respuesta = await Admin().PostAsync(Ruta, Json(Cuerpo("Barra")));

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var json = await LeerAsync(respuesta);
        Assert.Equal(43, json.GetProperty("codigoVinculacion").GetString()!.Length);
        Assert.Equal("Barra", json.GetProperty("nombre").GetString());
        Assert.NotNull(respuesta.Headers.Location);
        Assert.Contains("/api/r/la-esquina/s/centro/impresoras", respuesta.Headers.Location!.ToString());
        var guardada = Assert.Single(_fabrica.Impresion.Dispositivos);
        Assert.NotEqual(json.GetProperty("codigoVinculacion").GetString(), guardada.HuellaCodigo);
        Assert.Equal(64, guardada.HuellaCodigo.Length);
    }

    [Fact(DisplayName = "021/RF-03: POST inválido responde 400 \"Datos inválidos\" con errores por campo; nombre repetido 409")]
    public async Task Post_invalido_da_400_y_nombre_repetido_409()
    {
        var cliente = Admin();

        var invalido = await cliente.PostAsync(Ruta, Json("""{ "nombre": " ", "ancho": 70, "estaciones": [] }"""));

        Assert.Equal(HttpStatusCode.BadRequest, invalido.StatusCode);
        var json = await LeerAsync(invalido);
        Assert.Equal("Datos inválidos", json.GetProperty("title").GetString());
        var errores = json.GetProperty("errors");
        Assert.True(errores.TryGetProperty("nombre", out _));
        Assert.True(errores.TryGetProperty("ancho", out _));
        Assert.True(errores.TryGetProperty("estaciones", out _));

        await CrearAsync(cliente, Ruta, Cuerpo("Barra"));
        var repetido = await cliente.PostAsync(Ruta, Json(Cuerpo("BARRA")));
        Assert.Equal(HttpStatusCode.Conflict, repetido.StatusCode);
        Assert.Equal(
            "Ya existe una impresora con ese nombre en la sucursal.",
            (await LeerAsync(repetido)).GetProperty("detail").GetString());
    }

    [Fact(DisplayName = "021/RF-04: PUT responde 200 sin codigoVinculacion")]
    public async Task Put_edita_sin_codigo()
    {
        var cliente = Admin();
        var creada = await CrearAsync(cliente, Ruta, Cuerpo("Barra"));
        var id = creada.GetProperty("id").GetGuid();
        var huella = _fabrica.Impresion.Dispositivos.Single().HuellaCodigo;

        var respuesta = await cliente.PutAsync($"{Ruta}/{id}", Json(Cuerpo("Cocina caliente", 80, "\"Cocina\",\"Mostrador\"")));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var json = await LeerAsync(respuesta);
        Assert.Equal("Cocina caliente", json.GetProperty("nombre").GetString());
        Assert.Equal(80, json.GetProperty("ancho").GetInt32());
        Assert.False(json.TryGetProperty("codigoVinculacion", out _));
        Assert.Equal(huella, _fabrica.Impresion.Dispositivos.Single().HuellaCodigo);
    }

    [Fact(DisplayName = "021/RF-05: POST …/codigo responde 200 con un código distinto")]
    public async Task Regenerar_devuelve_codigo_distinto()
    {
        var cliente = Admin();
        var creada = await CrearAsync(cliente, Ruta, Cuerpo("Barra"));
        var id = creada.GetProperty("id").GetGuid();

        var respuesta = await cliente.PostAsync($"{Ruta}/{id}/codigo", null);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var json = await LeerAsync(respuesta);
        Assert.NotEqual(creada.GetProperty("codigoVinculacion").GetString(), json.GetProperty("codigoVinculacion").GetString());
        Assert.Equal(43, json.GetProperty("codigoVinculacion").GetString()!.Length);
    }

    [Fact(DisplayName = "021/RF-06: DELETE responde 204 y la impresora deja de listarse")]
    public async Task Delete_da_de_baja()
    {
        var cliente = Admin();
        var id = (await CrearAsync(cliente, Ruta, Cuerpo("Barra"))).GetProperty("id").GetGuid();

        var respuesta = await cliente.DeleteAsync($"{Ruta}/{id}");

        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
        Assert.Empty((await LeerAsync(await cliente.GetAsync(Ruta))).EnumerateArray());
        Assert.NotNull(_fabrica.Impresion.Dispositivos.Single().EliminadaEn);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.DeleteAsync($"{Ruta}/{id}")).StatusCode);
        // El nombre queda libre.
        await CrearAsync(cliente, Ruta, Cuerpo("Barra"));
    }

    [Fact(DisplayName = "021/RF-07: GET y PUT nunca incluyen codigoVinculacion")]
    public async Task Get_y_put_no_incluyen_codigo()
    {
        var cliente = Admin();
        var id = (await CrearAsync(cliente, Ruta, Cuerpo("Barra"))).GetProperty("id").GetGuid();

        var lista = await cliente.GetStringAsync(Ruta);
        var edicion = await (await cliente.PutAsync($"{Ruta}/{id}", Json(Cuerpo("Barra", 80)))).Content.ReadAsStringAsync();

        Assert.DoesNotContain("codigoVinculacion", lista, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("codigoVinculacion", edicion, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("huella", lista, StringComparison.OrdinalIgnoreCase);
    }

    [Fact(DisplayName = "021/RF-08: sin sesión 401; cajero y cocinero 403; administrador de sucursal de otra sucursal 404")]
    public async Task Autorizacion_por_rol_y_sucursal()
    {
        var id = (await CrearAsync(Admin(), Ruta, Cuerpo("Barra"))).GetProperty("id").GetGuid();
        var peticiones = new (HttpMethod Metodo, string Ruta, string? Cuerpo)[]
        {
            (HttpMethod.Get, Ruta, null),
            (HttpMethod.Post, Ruta, Cuerpo("Nueva")),
            (HttpMethod.Put, $"{Ruta}/{id}", Cuerpo("Barra")),
            (HttpMethod.Post, $"{Ruta}/{id}/codigo", null),
            (HttpMethod.Delete, $"{Ruta}/{id}", null),
        };

        async Task<HttpStatusCode> EnviarAsync(HttpClient cliente, (HttpMethod Metodo, string Ruta, string? Cuerpo) p)
        {
            using var mensaje = new HttpRequestMessage(p.Metodo, p.Ruta);
            if (p.Cuerpo is not null)
            {
                mensaje.Content = Json(p.Cuerpo);
            }

            return (await cliente.SendAsync(mensaje)).StatusCode;
        }

        foreach (var p in peticiones)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, await EnviarAsync(_fabrica.CreateClient(), p));
            Assert.Equal(HttpStatusCode.Forbidden, await EnviarAsync(ClienteDe(Rol.Cajero, null, _centro), p));
            Assert.Equal(HttpStatusCode.Forbidden, await EnviarAsync(ClienteDe(Rol.Cocinero, null, _centro), p));
            Assert.Equal(HttpStatusCode.NotFound, await EnviarAsync(ClienteDe(Rol.AdministradorSucursal, null, _norte), p));
        }

        Assert.Equal(HttpStatusCode.OK, (await ClienteDe(Rol.AdministradorSucursal, null, _centro).GetAsync(Ruta)).StatusCode);
    }

    [Fact(DisplayName = "021/RNF-03: el restaurante A y la sucursal A no ven ni modifican impresoras del B (404)")]
    public async Task Aislamiento_entre_restaurantes_y_sucursales()
    {
        var admin = Admin();
        var id = (await CrearAsync(admin, Ruta, Cuerpo("Barra"))).GetProperty("id").GetGuid();

        // Otra sucursal del mismo restaurante: la impresora no existe ahí.
        var norte = "/api/r/la-esquina/s/norte/impresoras";
        Assert.Empty((await LeerAsync(await admin.GetAsync(norte))).EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsync($"{norte}/{id}", Json(Cuerpo("X")))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"{norte}/{id}/codigo", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"{norte}/{id}")).StatusCode);

        // Otro restaurante: ni su sucursal ni la impresora son visibles.
        var otro = _fabrica.SembrarRestaurante("Otro", "otro");
        _fabrica.SembrarSucursal(otro.Id, "centro", "Centro", "C");
        var deOtro = ClienteDe(Rol.AdministradorGeneral, otro);
        var rutaOtro = "/api/r/otro/s/centro/impresoras";
        Assert.Empty((await LeerAsync(await deOtro.GetAsync(rutaOtro))).EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await deOtro.PutAsync($"{rutaOtro}/{id}", Json(Cuerpo("X")))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await deOtro.DeleteAsync($"{rutaOtro}/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await deOtro.GetAsync(Ruta)).StatusCode);
        Assert.Null(_fabrica.Impresion.Dispositivos.Single().EliminadaEn);
    }
}
