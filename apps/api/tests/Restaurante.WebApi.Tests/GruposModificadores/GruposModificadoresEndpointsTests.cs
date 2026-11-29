using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Tests.Infraestructura;
using static Restaurante.WebApi.Tests.Infraestructura.AfirmacionesHttp;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.WebApi.Tests.GruposModificadores;

[Collection(ColeccionApi.Nombre)]
public sealed class GruposModificadoresEndpointsTests : IDisposable
{
    private const string Ruta = "/api/r/resto-a/grupos-modificadores";

    private readonly FabricaApi _fabrica = new();
    private readonly RestauranteEntidad _a;
    private readonly RestauranteEntidad _b;

    public GruposModificadoresEndpointsTests()
    {
        _a = _fabrica.SembrarRestaurante("Resto A", "resto-a");
        _b = _fabrica.SembrarRestaurante("Resto B", "resto-b");
    }

    public void Dispose() => _fabrica.Dispose();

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

    private static async Task<JsonElement> LeerAsync(HttpResponseMessage respuesta)
    {
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    private GrupoModificadores SembrarGrupo(Guid restauranteId, string nombre, int minimo = 0, int maximo = 3)
    {
        var grupo = GrupoModificadores.Crear(
            restauranteId, new DatosGrupoModificadores(nombre, minimo, maximo), DateTimeOffset.UtcNow);
        _fabrica.Grupos.Grupos.Add(grupo);
        return grupo;
    }

    private Platillo SembrarPlatillo(Guid restauranteId, string nombre)
    {
        var platillo = Platillo.Crear(
            restauranteId, Guid.NewGuid(), new DatosPlatillo(nombre, null, null, 1, []), DateTimeOffset.UtcNow);
        _fabrica.Platillos.Platillos.Add(platillo);
        return platillo;
    }

    [Fact(DisplayName = "009/RF-01: POST devuelve 201 con Location y el grupo")]
    public async Task Alta_responde_201_con_location_y_el_grupo()
    {
        var respuesta = await PostJsonAsync(AdminDeA(), Ruta, """{"nombre":"Elige 2 guisos","minimo":2,"maximo":2}""");

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var raiz = await LeerAsync(respuesta);
        var id = raiz.GetProperty("id").GetGuid();
        Assert.Equal("Elige 2 guisos", raiz.GetProperty("nombre").GetString());
        Assert.Equal(2, raiz.GetProperty("minimo").GetInt32());
        Assert.Equal(2, raiz.GetProperty("maximo").GetInt32());
        Assert.True(raiz.GetProperty("esObligatorio").GetBoolean());
        Assert.True(raiz.GetProperty("activo").GetBoolean());
        Assert.Equal(0, raiz.GetProperty("platillosQueLoUsan").GetInt32());
        Assert.Equal($"/api/r/resto-a/grupos-modificadores/{id}", respuesta.Headers.Location?.ToString());
        var guardado = Assert.Single(_fabrica.Grupos.Grupos);
        Assert.Equal(_a.Id, guardado.RestauranteId);
        Assert.Equal(id, guardado.Id);
    }

    private static readonly string Largo25 = new('a', 25);

    [Theory(DisplayName = "009/RF-02: POST valida nombre, mínimo y máximo")]
    [InlineData("""{"nombre":"","minimo":0,"maximo":1}""", "nombre", "El nombre es obligatorio")]
    [InlineData("""{"nombre":"   ","minimo":0,"maximo":1}""", "nombre", "El nombre es obligatorio")]
    [InlineData("""{"minimo":0,"maximo":1}""", "nombre", "El nombre es obligatorio")]
    [InlineData("""{"nombre":"Largo25","minimo":0,"maximo":1}""", "nombre", "El nombre no puede superar 24 caracteres")]
    [InlineData("""{"nombre":"Ok","maximo":1}""", "minimo", "El mínimo es obligatorio")]
    [InlineData("""{"nombre":"Ok","minimo":null,"maximo":1}""", "minimo", "El mínimo es obligatorio")]
    [InlineData("""{"nombre":"Ok","minimo":-1,"maximo":1}""", "minimo", "El mínimo debe estar entre 0 y 10")]
    [InlineData("""{"nombre":"Ok","minimo":11,"maximo":10}""", "minimo", "El mínimo debe estar entre 0 y 10")]
    [InlineData("""{"nombre":"Ok","minimo":3,"maximo":2}""", "minimo", "El mínimo no puede ser mayor que el máximo")]
    [InlineData("""{"nombre":"Ok","minimo":0}""", "maximo", "El máximo es obligatorio")]
    [InlineData("""{"nombre":"Ok","minimo":0,"maximo":0}""", "maximo", "El máximo debe estar entre 1 y 10")]
    [InlineData("""{"nombre":"Ok","minimo":0,"maximo":11}""", "maximo", "El máximo debe estar entre 1 y 10")]
    [InlineData("""{"nombre":"Ok","minimo":1.5,"maximo":2}""", "minimo", "El cuerpo de la petición no es válido.")]
    [InlineData("""{"nombre":"Ok","minimo":"2","maximo":2}""", "minimo", "El cuerpo de la petición no es válido.")]
    [InlineData("""{"nombre":"Ok","minimo":0,"maximo":2.5}""", "maximo", "El cuerpo de la petición no es válido.")]
    [InlineData("""{"nombre":"Ok","minimo":0,"maximo":"3"}""", "maximo", "El cuerpo de la petición no es válido.")]
    public async Task DatosInvalidos_dan_400_por_campo(string cuerpo, string campo, string mensaje)
    {
        var respuesta = await PostJsonAsync(AdminDeA(), Ruta, cuerpo.Replace("Largo25", Largo25));

        await AssertValidacionAsync(respuesta, campo, mensaje);
        Assert.Empty(_fabrica.Grupos.Grupos);
    }

    [Fact(DisplayName = "009/RF-02: con nombre válido y regla inválida el 400 trae mínimo y máximo a la vez")]
    public async Task Regla_invalida_trae_los_dos_campos()
    {
        var respuesta = await PostJsonAsync(AdminDeA(), Ruta, """{"nombre":"Ok","minimo":11,"maximo":11}""");

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        var errores = (await LeerAsync(respuesta)).GetProperty("errors");
        Assert.Equal(["maximo", "minimo"], errores.EnumerateObject().Select(p => p.Name).Order());
        Assert.Empty(_fabrica.Grupos.Grupos);
    }

    [Fact(DisplayName = "009/RF-03: un nombre repetido da 409 en nombre, sin distinguir mayúsculas ni espacios")]
    public async Task Nombre_repetido_da_409_en_nombre()
    {
        SembrarGrupo(_a.Id, "Salsas");
        SembrarGrupo(_b.Id, "Extras");

        var repetido = await PostJsonAsync(AdminDeA(), Ruta, """{"nombre":"  SALSAS ","minimo":0,"maximo":2}""");

        Assert.Equal(HttpStatusCode.Conflict, repetido.StatusCode);
        Assert.Equal("application/problem+json", repetido.Content.Headers.ContentType?.MediaType);
        var raiz = await LeerAsync(repetido);
        Assert.Equal("Conflicto", raiz.GetProperty("title").GetString());
        var errores = raiz.GetProperty("errors");
        Assert.Equal(["nombre"], errores.EnumerateObject().Select(p => p.Name));
        Assert.Equal(
            ["Ya existe un grupo con ese nombre"],
            errores.GetProperty("nombre").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(2, _fabrica.Grupos.Grupos.Count);

        var ajeno = await PostJsonAsync(AdminDeA(), Ruta, """{"nombre":"extras","minimo":0,"maximo":2}""");

        Assert.Equal(HttpStatusCode.Created, ajeno.StatusCode);
    }

    [Fact(DisplayName = "009/RF-03: la validación (400) va antes que la unicidad (409)")]
    public async Task Validacion_va_antes_que_la_unicidad()
    {
        SembrarGrupo(_a.Id, "Salsas");

        var respuesta = await PostJsonAsync(AdminDeA(), Ruta, """{"nombre":"Salsas","minimo":5,"maximo":2}""");

        await AssertValidacionAsync(respuesta, "minimo", "El mínimo no puede ser mayor que el máximo");
    }

    [Fact(DisplayName = "009/RF-04: GET lista los grupos por nombre con su uso y su tipo")]
    public async Task Lista_ordenada_con_uso_y_tipo_sin_eliminados_ni_ajenos()
    {
        var zeta = SembrarGrupo(_a.Id, "Zeta", 1, 1);
        var alfa = SembrarGrupo(_a.Id, "Alfa", 0, 3);
        alfa.Desactivar();
        SembrarGrupo(_a.Id, "Borrado").Eliminar(DateTimeOffset.UtcNow);
        SembrarGrupo(_b.Id, "De otro");
        var taco = SembrarPlatillo(_a.Id, "Taco");
        var torta = SembrarPlatillo(_a.Id, "Torta");
        _fabrica.Grupos.VinculosPlatillo.Add(GrupoPlatillo.Crear(_a.Id, zeta.Id, taco.Id, DateTimeOffset.UtcNow));
        _fabrica.Grupos.VinculosPlatillo.Add(GrupoPlatillo.Crear(_a.Id, zeta.Id, torta.Id, DateTimeOffset.UtcNow));

        var respuesta = await AdminDeA().GetAsync(Ruta);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var lista = (await LeerAsync(respuesta)).EnumerateArray().ToList();
        Assert.Equal(["Alfa", "Zeta"], lista.Select(e => e.GetProperty("nombre").GetString()));
        Assert.Equal([false, true], lista.Select(e => e.GetProperty("activo").GetBoolean()));
        Assert.Equal([false, true], lista.Select(e => e.GetProperty("esObligatorio").GetBoolean()));
        Assert.Equal([0, 2], lista.Select(e => e.GetProperty("platillosQueLoUsan").GetInt32()));
    }

    [Fact(DisplayName = "009/RF-04: un platillo vinculado directo y por su variante cuenta una sola vez")]
    public async Task Platillo_por_dos_rutas_cuenta_una_vez()
    {
        var grupo = SembrarGrupo(_a.Id, "Salsas");
        var taco = SembrarPlatillo(_a.Id, "Taco");
        var variante = Variante.Crear(_a.Id, taco.Id, new DatosVariante("Grande", 10m, null), DateTimeOffset.UtcNow);
        _fabrica.Variantes.Variantes.Add(variante);
        _fabrica.Grupos.VinculosPlatillo.Add(GrupoPlatillo.Crear(_a.Id, grupo.Id, taco.Id, DateTimeOffset.UtcNow));
        _fabrica.Grupos.VinculosVariante.Add(GrupoVariante.Crear(_a.Id, grupo.Id, variante.Id, DateTimeOffset.UtcNow));

        var lista = (await LeerAsync(await AdminDeA().GetAsync(Ruta))).EnumerateArray().ToList();

        Assert.Equal(1, Assert.Single(lista).GetProperty("platillosQueLoUsan").GetInt32());
    }

    private async Task<int> UsoDeUnicoGrupoAsync()
    {
        var lista = (await LeerAsync(await AdminDeA().GetAsync(Ruta))).EnumerateArray().ToList();
        return Assert.Single(lista).GetProperty("platillosQueLoUsan").GetInt32();
    }

    [Fact(DisplayName = "009/RF-04: el uso no cuenta un platillo eliminado")]
    public async Task Uso_excluye_platillo_eliminado()
    {
        var grupo = SembrarGrupo(_a.Id, "Salsas");
        var vivo = SembrarPlatillo(_a.Id, "Taco");
        var eliminado = SembrarPlatillo(_a.Id, "Torta");
        eliminado.Eliminar(DateTimeOffset.UtcNow);
        _fabrica.Grupos.VinculosPlatillo.Add(GrupoPlatillo.Crear(_a.Id, grupo.Id, vivo.Id, DateTimeOffset.UtcNow));
        _fabrica.Grupos.VinculosPlatillo.Add(GrupoPlatillo.Crear(_a.Id, grupo.Id, eliminado.Id, DateTimeOffset.UtcNow));

        Assert.Equal(1, await UsoDeUnicoGrupoAsync());
    }

    [Fact(DisplayName = "009/RF-04: el uso no cuenta una variante eliminada")]
    public async Task Uso_excluye_variante_eliminada()
    {
        var grupo = SembrarGrupo(_a.Id, "Salsas");
        var taco = SembrarPlatillo(_a.Id, "Taco");
        var variante = Variante.Crear(_a.Id, taco.Id, new DatosVariante("Grande", 10m, null), DateTimeOffset.UtcNow);
        variante.Eliminar(DateTimeOffset.UtcNow);
        _fabrica.Variantes.Variantes.Add(variante);
        _fabrica.Grupos.VinculosVariante.Add(GrupoVariante.Crear(_a.Id, grupo.Id, variante.Id, DateTimeOffset.UtcNow));

        Assert.Equal(0, await UsoDeUnicoGrupoAsync());
    }

    [Fact(DisplayName = "009/RF-04: el uso no cuenta vínculos de otro restaurante")]
    public async Task Uso_excluye_vinculos_de_otro_restaurante()
    {
        var grupo = SembrarGrupo(_a.Id, "Salsas");
        var ajeno = SembrarPlatillo(_b.Id, "Ajeno");
        var varianteAjena = Variante.Crear(_b.Id, ajeno.Id, new DatosVariante("Grande", 10m, null), DateTimeOffset.UtcNow);
        _fabrica.Variantes.Variantes.Add(varianteAjena);
        _fabrica.Grupos.VinculosPlatillo.Add(GrupoPlatillo.Crear(_b.Id, grupo.Id, ajeno.Id, DateTimeOffset.UtcNow));
        _fabrica.Grupos.VinculosVariante.Add(GrupoVariante.Crear(_b.Id, grupo.Id, varianteAjena.Id, DateTimeOffset.UtcNow));

        Assert.Equal(0, await UsoDeUnicoGrupoAsync());
    }

    [Fact(DisplayName = "009/RF-04: un grupo sin platillo vigente tiene uso 0")]
    public async Task Grupo_sin_platillo_vigente_tiene_uso_cero()
    {
        SembrarGrupo(_a.Id, "Salsas");

        Assert.Equal(0, await UsoDeUnicoGrupoAsync());
    }

    [Fact(DisplayName = "009/RF-04: un restaurante sin grupos recibe una lista vacía")]
    public async Task Sin_grupos_lista_vacia()
    {
        var respuesta = await AdminDeA().GetAsync(Ruta);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Empty((await LeerAsync(respuesta)).EnumerateArray());
    }

    [Theory(DisplayName = "009/RF-18: otros roles reciben 403")]
    [InlineData(Rol.AdministradorSucursal, "POST")]
    [InlineData(Rol.AdministradorSucursal, "GET")]
    [InlineData(Rol.Cajero, "POST")]
    [InlineData(Rol.Cajero, "GET")]
    [InlineData(Rol.Cocinero, "POST")]
    [InlineData(Rol.Cocinero, "GET")]
    public async Task Otro_rol_recibe_403(Rol rol, string metodo)
    {
        var cliente = ClienteComo(rol, _a.Id);

        var respuesta = metodo == "POST"
            ? await PostJsonAsync(cliente, Ruta, """{"nombre":"Salsas","minimo":0,"maximo":2}""")
            : await cliente.GetAsync(Ruta);

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.Empty(_fabrica.Grupos.Grupos);
    }
}
