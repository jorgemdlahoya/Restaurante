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

    private static Task<HttpResponseMessage> PutJsonAsync(HttpClient cliente, string ruta, string json) =>
        cliente.PutAsync(ruta, new StringContent(json, Encoding.UTF8, "application/json"));

    private static string RutaVariante(Guid id) => $"/api/r/resto-a/variantes/{id}";

    [Fact(DisplayName = "007/RF-05: GET lista las variantes no eliminadas por precio y nombre")]
    public async Task Lista_ordenada_sin_eliminadas_ni_de_otro_platillo()
    {
        var jugo = SembrarPlatillo(_a.Id, "Jugo");
        SembrarVariante(_a.Id, _agua.Id, "Grande");
        var chica = SembrarVariante(_a.Id, _agua.Id, "Chica");
        chica.Desactivar();
        SembrarVariante(_a.Id, _agua.Id, "Borrada").Eliminar(DateTimeOffset.UtcNow);
        SembrarVariante(_a.Id, jugo.Id, "De jugo");

        var respuesta = await AdminDeA().GetAsync(Ruta);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var lista = (await LeerAsync(respuesta)).EnumerateArray().ToList();
        Assert.Equal(["Chica", "Grande"], lista.Select(e => e.GetProperty("nombre").GetString()));
        Assert.Equal([false, true], lista.Select(e => e.GetProperty("activa").GetBoolean()));
        Assert.All(lista, e => Assert.Equal(_agua.Id, e.GetProperty("platilloId").GetGuid()));
    }

    [Theory(DisplayName = "007/RF-06: la lista de un platillo inexistente, eliminado o de otro restaurante da 404")]
    [InlineData("inexistente")]
    [InlineData("eliminado")]
    [InlineData("ajeno")]
    public async Task Lista_de_platillo_no_disponible_da_404(string caso)
    {
        var id = caso switch
        {
            "eliminado" => EliminadoDeA().Id,
            "ajeno" => SembrarPlatillo(_b.Id, "Ajeno").Id,
            _ => Guid.NewGuid(),
        };

        var respuesta = await AdminDeA().GetAsync(RutaDe(id));

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        var raiz = await LeerAsync(respuesta);
        Assert.Equal("No encontrado", raiz.GetProperty("title").GetString());
        Assert.Equal("Platillo no encontrado", raiz.GetProperty("detail").GetString());
    }

    [Fact(DisplayName = "007/RF-07: editar cambia nombre, precio y SKU")]
    public async Task Editar_cambia_nombre_precio_y_sku()
    {
        var variante = SembrarVariante(_a.Id, _agua.Id, "Chico", "VIEJO");

        var respuesta = await PutJsonAsync(AdminDeA(), RutaVariante(variante.Id),
            """{"nombre":"Grande","precio":45.5,"sku":"nuevo-1"}""");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var raiz = await LeerAsync(respuesta);
        Assert.Equal(variante.Id, raiz.GetProperty("id").GetGuid());
        Assert.Equal("Grande", raiz.GetProperty("nombre").GetString());
        Assert.Equal(45.5m, raiz.GetProperty("precio").GetDecimal());
        Assert.Equal("nuevo-1", raiz.GetProperty("sku").GetString());
        Assert.Equal("Grande", variante.Nombre);
        Assert.Equal(45.50m, variante.Precio);
    }

    [Fact(DisplayName = "007/RF-07: cambiar sólo mayúsculas no choca consigo misma")]
    public async Task Cambiar_solo_mayusculas_no_choca_consigo_misma()
    {
        var variante = SembrarVariante(_a.Id, _agua.Id, "1 litro", "agu-1l");

        var respuesta = await PutJsonAsync(AdminDeA(), RutaVariante(variante.Id),
            """{"nombre":"1 LITRO","precio":10,"sku":"AGU-1L"}""");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("1 LITRO", variante.Nombre);
        Assert.Equal("AGU-1L", variante.Sku);
    }

    [Fact(DisplayName = "007/RF-07: el nombre de otra variante del platillo da 409")]
    public async Task Editar_con_nombre_de_otra_variante_da_409()
    {
        SembrarVariante(_a.Id, _agua.Id, "Grande");
        var chica = SembrarVariante(_a.Id, _agua.Id, "Chica");

        var respuesta = await PutJsonAsync(AdminDeA(), RutaVariante(chica.Id), """{"nombre":" GRANDE ","precio":10}""");

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        var errores = (await LeerAsync(respuesta)).GetProperty("errors");
        Assert.Equal(["nombre"], errores.EnumerateObject().Select(p => p.Name));
        Assert.Equal("Chica", chica.Nombre);
    }

    [Fact(DisplayName = "007/RF-07: editar con datos inválidos da 400 antes de buscar la variante")]
    public async Task Editar_con_datos_invalidos_da_400()
    {
        var variante = SembrarVariante(_a.Id, _agua.Id, "Chica");

        var respuesta = await PutJsonAsync(AdminDeA(), RutaVariante(variante.Id), """{"nombre":"Ok","precio":1.005}""");

        await AssertValidacionAsync(respuesta, "precio", "El precio debe tener como máximo 2 decimales");
        Assert.Equal(10m, variante.Precio);
    }

    [Fact(DisplayName = "007/RF-08: desactivar la única variante activa se permite")]
    public async Task Desactivar_la_unica_activa_se_permite()
    {
        var variante = SembrarVariante(_a.Id, _agua.Id, "Regular");

        var apagar = await PutJsonAsync(AdminDeA(), $"{RutaVariante(variante.Id)}/estado", """{"activa":false}""");

        Assert.Equal(HttpStatusCode.OK, apagar.StatusCode);
        Assert.False((await LeerAsync(apagar)).GetProperty("activa").GetBoolean());
        Assert.False(variante.Activa);

        var encender = await PutJsonAsync(AdminDeA(), $"{RutaVariante(variante.Id)}/estado", """{"activa":true}""");

        Assert.True((await LeerAsync(encender)).GetProperty("activa").GetBoolean());
    }

    [Fact(DisplayName = "007/RF-08: una inactiva sigue en la lista y con su SKU reservado")]
    public async Task Inactiva_sigue_en_la_lista_y_con_su_sku_reservado()
    {
        var variante = SembrarVariante(_a.Id, _agua.Id, "Grande", "abc-1");
        await PutJsonAsync(AdminDeA(), $"{RutaVariante(variante.Id)}/estado", """{"activa":false}""");

        var lista = (await LeerAsync(await AdminDeA().GetAsync(Ruta))).EnumerateArray().ToList();
        var conflicto = await PostJsonAsync(AdminDeA(), Ruta, """{"nombre":"Chico","precio":10,"sku":"ABC-1"}""");

        Assert.Single(lista);
        Assert.False(lista[0].GetProperty("activa").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, conflicto.StatusCode);
    }

    [Theory(DisplayName = "007/RF-08: estado sin activa o no booleano da 400 en activa")]
    [InlineData("{}", "El estado es obligatorio")]
    [InlineData("""{"activa":null}""", "El estado es obligatorio")]
    [InlineData("""{"activa":"si"}""", "El cuerpo de la petición no es válido.")]
    [InlineData("""{"activa":"true"}""", "El cuerpo de la petición no es válido.")]
    public async Task Estado_invalido_da_400_en_activa(string cuerpo, string mensaje)
    {
        var variante = SembrarVariante(_a.Id, _agua.Id, "Regular");

        var respuesta = await PutJsonAsync(AdminDeA(), $"{RutaVariante(variante.Id)}/estado", cuerpo);

        await AssertValidacionAsync(respuesta, "activa", mensaje);
        Assert.True(variante.Activa);
    }

    [Theory(DisplayName = "007/RF-11: editar o cambiar estado de una variante inexistente, eliminada, de otro restaurante o de un platillo eliminado da 404")]
    [InlineData("inexistente")]
    [InlineData("eliminada")]
    [InlineData("ajena")]
    [InlineData("platillo-eliminado")]
    public async Task Editar_o_cambiar_estado_no_disponible_da_404(string caso)
    {
        var id = caso switch
        {
            "eliminada" => EliminadaDeA().Id,
            "ajena" => SembrarVariante(_b.Id, SembrarPlatillo(_b.Id, "Ajeno").Id, "Ajena").Id,
            "platillo-eliminado" => DePlatilloEliminado().Id,
            _ => Guid.NewGuid(),
        };
        var cliente = AdminDeA();

        var editar = await PutJsonAsync(cliente, RutaVariante(id), """{"nombre":"Nueva","precio":10}""");
        var estado = await PutJsonAsync(cliente, $"{RutaVariante(id)}/estado", """{"activa":false}""");

        foreach (var respuesta in new[] { editar, estado })
        {
            Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
            var raiz = await LeerAsync(respuesta);
            Assert.Equal("No encontrado", raiz.GetProperty("title").GetString());
            Assert.Equal("Variante no encontrada", raiz.GetProperty("detail").GetString());
        }
    }

    private Variante EliminadaDeA()
    {
        var variante = SembrarVariante(_a.Id, _agua.Id, "Borrada");
        variante.Eliminar(DateTimeOffset.UtcNow);
        return variante;
    }

    private Variante DePlatilloEliminado()
    {
        var platillo = EliminadoDeA();
        return SembrarVariante(_a.Id, platillo.Id, "Huérfana");
    }

    [Fact(DisplayName = "007/RF-12: lista, edición y estado exigen administrador_general")]
    public async Task Lista_edicion_y_estado_con_cajero_dan_403()
    {
        var variante = SembrarVariante(_a.Id, _agua.Id, "Regular");
        var cajero = ClienteComo(Rol.Cajero, _a.Id);

        var lista = await cajero.GetAsync(Ruta);
        var editar = await PutJsonAsync(cajero, RutaVariante(variante.Id), """{"nombre":"Nueva","precio":10}""");
        var estado = await PutJsonAsync(cajero, $"{RutaVariante(variante.Id)}/estado", """{"activa":false}""");

        Assert.All([lista, editar, estado], r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
        Assert.Equal("Regular", variante.Nombre);
        Assert.True(variante.Activa);
    }

    [Fact(DisplayName = "007/RF-09: eliminar responde 204, la quita de la lista y libera nombre y SKU")]
    public async Task Eliminar_responde_204_y_libera_nombre_y_sku()
    {
        var regular = SembrarVariante(_a.Id, _agua.Id, "Regular", "AGU-R");
        SembrarVariante(_a.Id, _agua.Id, "Grande");
        var cliente = AdminDeA();

        var respuesta = await cliente.DeleteAsync(RutaVariante(regular.Id));

        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
        Assert.Equal(0, respuesta.Content.Headers.ContentLength ?? 0);
        var lista = (await LeerAsync(await cliente.GetAsync(Ruta))).EnumerateArray().ToList();
        Assert.DoesNotContain(lista, v => v.GetProperty("id").GetGuid() == regular.Id);
        var alta = await PostJsonAsync(cliente, Ruta, """{"nombre":"Regular","precio":10,"sku":"agu-r"}""");
        Assert.Equal(HttpStatusCode.Created, alta.StatusCode);
        Assert.NotNull(regular.EliminadaEn);
    }

    [Fact(DisplayName = "007/RF-10: eliminar la única variante da 409 y no la elimina")]
    public async Task Eliminar_la_unica_variante_da_409()
    {
        var unica = SembrarVariante(_a.Id, _agua.Id, "Regular");

        var respuesta = await AdminDeA().DeleteAsync(RutaVariante(unica.Id));

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        var raiz = await LeerAsync(respuesta);
        Assert.Equal("Conflicto", raiz.GetProperty("title").GetString());
        Assert.Equal("No se puede eliminar la única variante del platillo", raiz.GetProperty("detail").GetString());
        Assert.False(raiz.TryGetProperty("errors", out _));
        Assert.Null(unica.EliminadaEn);
    }

    [Fact(DisplayName = "007/RF-10: con una inactiva y otra activa se puede eliminar cualquiera")]
    public async Task Con_inactiva_y_activa_se_puede_eliminar_cualquiera()
    {
        var activa = SembrarVariante(_a.Id, _agua.Id, "Activa");
        var inactiva = SembrarVariante(_a.Id, _agua.Id, "Inactiva");
        inactiva.Desactivar();
        var cliente = AdminDeA();

        var primera = await cliente.DeleteAsync(RutaVariante(activa.Id));

        Assert.Equal(HttpStatusCode.NoContent, primera.StatusCode);
        var segunda = await cliente.DeleteAsync(RutaVariante(inactiva.Id));
        Assert.Equal(HttpStatusCode.Conflict, segunda.StatusCode);
        Assert.Null(inactiva.EliminadaEn);
    }

    [Theory(DisplayName = "007/RF-11: eliminar una variante inexistente o ya eliminada da 404")]
    [InlineData("inexistente")]
    [InlineData("eliminada")]
    [InlineData("ajena")]
    [InlineData("platillo-eliminado")]
    public async Task Eliminar_no_disponible_da_404(string caso)
    {
        var id = caso switch
        {
            "eliminada" => EliminadaDeA().Id,
            "ajena" => SembrarVariante(_b.Id, SembrarPlatillo(_b.Id, "Ajeno").Id, "Ajena").Id,
            "platillo-eliminado" => DePlatilloEliminado().Id,
            _ => Guid.NewGuid(),
        };

        var respuesta = await AdminDeA().DeleteAsync(RutaVariante(id));

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        var raiz = await LeerAsync(respuesta);
        Assert.Equal("No encontrado", raiz.GetProperty("title").GetString());
        Assert.Equal("Variante no encontrada", raiz.GetProperty("detail").GetString());
    }

    [Fact(DisplayName = "007/RF-12: eliminar exige administrador_general")]
    public async Task Eliminar_con_cajero_da_403()
    {
        var variante = SembrarVariante(_a.Id, _agua.Id, "Regular");
        SembrarVariante(_a.Id, _agua.Id, "Grande");

        var respuesta = await ClienteComo(Rol.Cajero, _a.Id).DeleteAsync(RutaVariante(variante.Id));

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.Null(variante.EliminadaEn);
    }

    [Fact(DisplayName = "007/RF-13: eliminar un platillo elimina sus variantes")]
    public async Task Eliminar_platillo_elimina_sus_variantes()
    {
        var uno = SembrarVariante(_a.Id, _agua.Id, "Regular");
        var dos = SembrarVariante(_a.Id, _agua.Id, "Grande");
        var otro = SembrarVariante(_a.Id, SembrarPlatillo(_a.Id, "Jugo").Id, "Regular");

        var respuesta = await AdminDeA().DeleteAsync($"/api/r/resto-a/platillos/{_agua.Id}");

        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
        Assert.NotNull(_agua.EliminadaEn);
        Assert.Equal(_agua.EliminadaEn, uno.EliminadaEn);
        Assert.Equal(_agua.EliminadaEn, dos.EliminadaEn);
        Assert.Null(otro.EliminadaEn);
    }

    [Fact(DisplayName = "007/RF-13: tras eliminar el platillo su SKU se puede usar en otro")]
    public async Task Tras_eliminar_platillo_su_sku_se_puede_usar_en_otro()
    {
        SembrarVariante(_a.Id, _agua.Id, "Regular", "AGU-1");
        var jugo = SembrarPlatillo(_a.Id, "Jugo");
        var cliente = AdminDeA();

        var antes = await PostJsonAsync(cliente, RutaDe(jugo.Id), """{"nombre":"Chico","precio":10,"sku":"agu-1"}""");
        Assert.Equal(HttpStatusCode.Conflict, antes.StatusCode);
        await cliente.DeleteAsync($"/api/r/resto-a/platillos/{_agua.Id}");
        var despues = await PostJsonAsync(cliente, RutaDe(jugo.Id), """{"nombre":"Chico","precio":10,"sku":"agu-1"}""");

        Assert.Equal(HttpStatusCode.Created, despues.StatusCode);
    }
}
