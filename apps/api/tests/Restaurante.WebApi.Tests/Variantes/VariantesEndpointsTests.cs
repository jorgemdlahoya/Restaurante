using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Tests.Infraestructura;
using static Restaurante.WebApi.Tests.Infraestructura.AfirmacionesHttp;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.WebApi.Tests.Variantes;

[Collection(ColeccionApi.Nombre)]
public sealed class VariantesEndpointsTests : IDisposable
{
    private readonly FabricaApi _fabrica = new();
    private readonly RestauranteEntidad _a;
    private readonly RestauranteEntidad _b;
    private readonly Platillo _agua;

    public VariantesEndpointsTests()
    {
        _a = _fabrica.SembrarRestaurante("Resto A", "resto-a");
        _b = _fabrica.SembrarRestaurante("Resto B", "resto-b");
        _agua = SembrarPlatillo(_a.Id, "Agua");
    }

    public void Dispose() => _fabrica.Dispose();

    private static string RutaDe(Guid platilloId) => $"/api/r/resto-a/platillos/{platilloId}/variantes";

    private string Ruta => RutaDe(_agua.Id);

    private HttpClient ClienteComo(Rol rol, Guid? restauranteId)
    {
        var cliente = _fabrica.CreateClient();
        cliente.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _fabrica.EmitirToken(rol, restauranteId: restauranteId));
        return cliente;
    }

    private HttpClient AdminDeA() => ClienteComo(Rol.AdministradorGeneral, _a.Id);

    private static Task<HttpResponseMessage> PostJsonAsync(HttpClient cliente, string ruta, string json) =>
        cliente.PostAsync(ruta, new StringContent(json, Encoding.UTF8, "application/json"));

    private Platillo SembrarPlatillo(Guid restauranteId, string nombre)
    {
        var platillo = Platillo.Crear(
            restauranteId, Guid.NewGuid(), new DatosPlatillo(nombre, null, null, 1, []), DateTimeOffset.UtcNow);
        _fabrica.Platillos.Platillos.Add(platillo);
        return platillo;
    }

    private Variante SembrarVariante(Guid restauranteId, Guid platilloId, string nombre, string? sku = null)
    {
        var variante = Variante.Crear(
            restauranteId, platilloId, new DatosVariante(nombre, 10m, sku), DateTimeOffset.UtcNow);
        _fabrica.Variantes.Variantes.Add(variante);
        return variante;
    }

    private const string CuerpoValido = """{"nombre":"1 litro","precio":45.5,"sku":"AGU-1L"}""";

    [Fact(DisplayName = "007/RF-02: POST devuelve 201 con Location y la variante")]
    public async Task Alta_responde_201_con_location_y_la_variante()
    {
        var respuesta = await PostJsonAsync(AdminDeA(), Ruta, CuerpoValido);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        var raiz = json.RootElement;
        var id = raiz.GetProperty("id").GetGuid();
        Assert.Equal(_agua.Id, raiz.GetProperty("platilloId").GetGuid());
        Assert.Equal("1 litro", raiz.GetProperty("nombre").GetString());
        Assert.Equal(45.5m, raiz.GetProperty("precio").GetDecimal());
        Assert.Equal("AGU-1L", raiz.GetProperty("sku").GetString());
        Assert.True(raiz.GetProperty("activa").GetBoolean());
        Assert.Equal($"/api/r/resto-a/variantes/{id}", respuesta.Headers.Location?.ToString());
        var guardada = Assert.Single(_fabrica.Variantes.Variantes);
        Assert.Equal(_a.Id, guardada.RestauranteId);
        Assert.Equal(id, guardada.Id);
        Assert.Equal(45.50m, guardada.Precio);
    }

    private static readonly string Largo25 = new('a', 25);
    private static readonly string Largo41 = new('a', 41);

    [Theory(DisplayName = "007/RF-03: datos inválidos dan 400 por campo")]
    [InlineData("""{"nombre":"","precio":10}""", "nombre", "El nombre es obligatorio")]
    [InlineData("""{"nombre":"Largo25","precio":10}""", "nombre", "El nombre no puede superar 24 caracteres")]
    [InlineData("""{"nombre":"Ok"}""", "precio", "El precio es obligatorio")]
    [InlineData("""{"nombre":"Ok","precio":-1}""", "precio", "El precio no puede ser negativo")]
    [InlineData("""{"nombre":"Ok","precio":100000}""", "precio", "El precio no puede superar 99,999.99")]
    [InlineData("""{"nombre":"Ok","precio":1.005}""", "precio", "El precio debe tener como máximo 2 decimales")]
    [InlineData("""{"nombre":"Ok","precio":"45"}""", "precio", "El cuerpo de la petición no es válido.")]
    [InlineData("""{"nombre":"Ok","precio":"abc"}""", "precio", "El cuerpo de la petición no es válido.")]
    [InlineData("""{"nombre":"Ok","precio":10,"sku":"ab c"}""", "sku", "El SKU sólo admite letras, números, guiones y guion bajo (hasta 40)")]
    [InlineData("""{"nombre":"Ok","precio":10,"sku":"Largo41"}""", "sku", "El SKU sólo admite letras, números, guiones y guion bajo (hasta 40)")]
    public async Task DatosInvalidos_dan_400_por_campo(string cuerpo, string campo, string mensaje)
    {
        var json = cuerpo.Replace("Largo25", Largo25).Replace("Largo41", Largo41);

        var respuesta = await PostJsonAsync(AdminDeA(), Ruta, json);

        await AssertValidacionAsync(respuesta, campo, mensaje);
        Assert.Empty(_fabrica.Variantes.Variantes);
    }

    [Fact(DisplayName = "007/RF-03: un SKU en blanco se guarda como ausente")]
    public async Task Sku_en_blanco_se_guarda_como_ausente()
    {
        var respuesta = await PostJsonAsync(AdminDeA(), Ruta, """{"nombre":"Chico","precio":10,"sku":"   "}""");

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("sku").ValueKind);
        Assert.Null(Assert.Single(_fabrica.Variantes.Variantes).Sku);
    }

    private static async Task<JsonElement> LeerAsync(HttpResponseMessage respuesta)
    {
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    [Fact(DisplayName = "007/RF-04: nombre repetido en el mismo platillo da 409 y en otro platillo se acepta")]
    public async Task Nombre_repetido_da_409_y_en_otro_platillo_se_acepta()
    {
        SembrarVariante(_a.Id, _agua.Id, "1 Litro");

        var repetido = await PostJsonAsync(AdminDeA(), Ruta, """{"nombre":" 1 LITRO ","precio":20}""");

        Assert.Equal(HttpStatusCode.Conflict, repetido.StatusCode);
        Assert.Equal("application/problem+json", repetido.Content.Headers.ContentType?.MediaType);
        var raiz = await LeerAsync(repetido);
        Assert.Equal("Conflicto", raiz.GetProperty("title").GetString());
        var errores = raiz.GetProperty("errors");
        Assert.Equal(["nombre"], errores.EnumerateObject().Select(p => p.Name));
        Assert.Equal(
            ["Ya existe una variante con ese nombre en este platillo"],
            errores.GetProperty("nombre").EnumerateArray().Select(e => e.GetString()));
        Assert.Single(_fabrica.Variantes.Variantes);

        var otro = SembrarPlatillo(_a.Id, "Jugo");
        var aceptado = await PostJsonAsync(AdminDeA(), RutaDe(otro.Id), """{"nombre":"1 litro","precio":20}""");

        Assert.Equal(HttpStatusCode.Created, aceptado.StatusCode);
        Assert.Equal(2, _fabrica.Variantes.Variantes.Count);
    }

    [Fact(DisplayName = "007/RF-04: un SKU de otra variante del restaurante da 409 sin distinguir mayúsculas")]
    public async Task Sku_de_otra_variante_da_409_sin_distinguir_mayusculas()
    {
        var jugo = SembrarPlatillo(_a.Id, "Jugo");
        SembrarVariante(_a.Id, jugo.Id, "Grande", "abc-1");

        var respuesta = await PostJsonAsync(AdminDeA(), Ruta, """{"nombre":"Chico","precio":10,"sku":"ABC-1"}""");

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        var errores = (await LeerAsync(respuesta)).GetProperty("errors");
        Assert.Equal(["sku"], errores.EnumerateObject().Select(p => p.Name));
        Assert.Equal(
            ["Ya existe una variante con ese SKU"],
            errores.GetProperty("sku").EnumerateArray().Select(e => e.GetString()));
        Assert.Single(_fabrica.Variantes.Variantes);
    }

    [Fact(DisplayName = "007/RF-04: el mismo SKU en otro restaurante se acepta")]
    public async Task Mismo_sku_en_otro_restaurante_se_acepta()
    {
        var ajeno = SembrarPlatillo(_b.Id, "Agua");
        SembrarVariante(_b.Id, ajeno.Id, "Grande", "ABC-1");

        var respuesta = await PostJsonAsync(AdminDeA(), Ruta, """{"nombre":"Grande","precio":10,"sku":"abc-1"}""");

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.Equal(2, _fabrica.Variantes.Variantes.Count);
    }

    [Theory(DisplayName = "007/RF-06: un platillo inexistente, eliminado o de otro restaurante da 404")]
    [InlineData("inexistente")]
    [InlineData("eliminado")]
    [InlineData("ajeno")]
    public async Task Platillo_no_disponible_da_404(string caso)
    {
        var id = caso switch
        {
            "eliminado" => EliminadoDeA().Id,
            "ajeno" => SembrarPlatillo(_b.Id, "Ajeno").Id,
            _ => Guid.NewGuid(),
        };

        var respuesta = await PostJsonAsync(AdminDeA(), RutaDe(id), CuerpoValido);

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        var raiz = await LeerAsync(respuesta);
        Assert.Equal("No encontrado", raiz.GetProperty("title").GetString());
        Assert.Equal("Platillo no encontrado", raiz.GetProperty("detail").GetString());
        Assert.Empty(_fabrica.Variantes.Variantes);
    }

    private Platillo EliminadoDeA()
    {
        var platillo = SembrarPlatillo(_a.Id, "Borrado");
        platillo.Eliminar(DateTimeOffset.UtcNow);
        return platillo;
    }

    [Theory(DisplayName = "007/RF-12: un rol distinto de administrador_general recibe 403")]
    [InlineData(Rol.Cajero)]
    [InlineData(Rol.Cocinero)]
    [InlineData(Rol.AdministradorSucursal)]
    [InlineData(Rol.AdministradorPlataforma)]
    public async Task Otro_rol_recibe_403(Rol rol)
    {
        var restauranteId = rol == Rol.AdministradorPlataforma ? (Guid?)null : _a.Id;

        var respuesta = await PostJsonAsync(ClienteComo(rol, restauranteId), Ruta, CuerpoValido);

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.Empty(_fabrica.Variantes.Variantes);
    }
}
