using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Tests.Infraestructura;
using static Restaurante.WebApi.Tests.Infraestructura.AfirmacionesHttp;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.WebApi.Tests.OpcionesModificador;

[Collection(ColeccionApi.Nombre)]
public sealed class OpcionesEndpointsTests : IDisposable
{
    private readonly FabricaApi _fabrica = new();
    private readonly RestauranteEntidad _a;
    private readonly RestauranteEntidad _b;
    private readonly GrupoModificadores _grupo;

    public OpcionesEndpointsTests()
    {
        _a = _fabrica.SembrarRestaurante("Resto A", "resto-a");
        _b = _fabrica.SembrarRestaurante("Resto B", "resto-b");
        _grupo = SembrarGrupo(_a.Id, "Extras");
    }

    public void Dispose() => _fabrica.Dispose();

    private string Ruta => RutaDe(_grupo.Id);

    private static string RutaDe(Guid grupoId) => $"/api/r/resto-a/grupos-modificadores/{grupoId}/opciones";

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

    private GrupoModificadores SembrarGrupo(Guid restauranteId, string nombre)
    {
        var grupo = GrupoModificadores.Crear(
            restauranteId, new DatosGrupoModificadores(nombre, 0, 3), DateTimeOffset.UtcNow);
        _fabrica.Grupos.Grupos.Add(grupo);
        return grupo;
    }

    private OpcionModificador SembrarOpcion(
        Guid restauranteId, Guid grupoId, string nombre, decimal precio = 0m, int orden = 1)
    {
        var opcion = OpcionModificador.Crear(
            restauranteId, grupoId, new DatosOpcionModificador(nombre, precio, orden), DateTimeOffset.UtcNow);
        _fabrica.Opciones.Opciones.Add(opcion);
        return opcion;
    }

    [Fact(DisplayName = "011/RF-01: POST crea la opción activa y responde 201 con Location")]
    public async Task Alta_responde_201_con_location_y_la_opcion()
    {
        var respuesta = await PostJsonAsync(
            AdminDeA(), Ruta, """{"nombre":"Huevo extra","precioExtra":10.5,"orden":1}""");

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var raiz = await LeerAsync(respuesta);
        var id = raiz.GetProperty("id").GetGuid();
        Assert.Equal(_grupo.Id, raiz.GetProperty("grupoId").GetGuid());
        Assert.Equal("Huevo extra", raiz.GetProperty("nombre").GetString());
        Assert.Equal(10.5m, raiz.GetProperty("precioExtra").GetDecimal());
        Assert.Equal(1, raiz.GetProperty("orden").GetInt32());
        Assert.True(raiz.GetProperty("activa").GetBoolean());
        Assert.Equal($"/api/r/resto-a/opciones/{id}", respuesta.Headers.Location?.ToString());
        var guardada = Assert.Single(_fabrica.Opciones.Opciones);
        Assert.Equal(_a.Id, guardada.RestauranteId);
        Assert.Equal(id, guardada.Id);
        Assert.Equal(10.50m, guardada.PrecioExtra);
    }

    private static readonly string Largo25 = new('a', 25);

    [Theory(DisplayName = "011/RF-02: POST valida nombre, costo extra y orden")]
    [InlineData("""{"nombre":"","precioExtra":0,"orden":1}""", "nombre", "El nombre es obligatorio")]
    [InlineData("""{"nombre":"   ","precioExtra":0,"orden":1}""", "nombre", "El nombre es obligatorio")]
    [InlineData("""{"precioExtra":0,"orden":1}""", "nombre", "El nombre es obligatorio")]
    [InlineData("""{"nombre":"Largo25","precioExtra":0,"orden":1}""", "nombre", "El nombre no puede superar 24 caracteres")]
    [InlineData("""{"nombre":"Ok","orden":1}""", "precioExtra", "El costo extra es obligatorio")]
    [InlineData("""{"nombre":"Ok","precioExtra":null,"orden":1}""", "precioExtra", "El costo extra es obligatorio")]
    [InlineData("""{"nombre":"Ok","precioExtra":-1,"orden":1}""", "precioExtra", "El costo extra no puede ser negativo")]
    [InlineData("""{"nombre":"Ok","precioExtra":100000,"orden":1}""", "precioExtra", "El costo extra no puede superar 99,999.99")]
    [InlineData("""{"nombre":"Ok","precioExtra":1.005,"orden":1}""", "precioExtra", "El costo extra debe tener como máximo 2 decimales")]
    [InlineData("""{"nombre":"Ok","precioExtra":"10","orden":1}""", "precioExtra", "El cuerpo de la petición no es válido.")]
    [InlineData("""{"nombre":"Ok","precioExtra":"abc","orden":1}""", "precioExtra", "El cuerpo de la petición no es válido.")]
    [InlineData("""{"nombre":"Ok","precioExtra":0}""", "orden", "El orden es obligatorio")]
    [InlineData("""{"nombre":"Ok","precioExtra":0,"orden":null}""", "orden", "El orden es obligatorio")]
    [InlineData("""{"nombre":"Ok","precioExtra":0,"orden":0}""", "orden", "El orden debe ser un entero mayor o igual que 1")]
    [InlineData("""{"nombre":"Ok","precioExtra":0,"orden":-3}""", "orden", "El orden debe ser un entero mayor o igual que 1")]
    [InlineData("""{"nombre":"Ok","precioExtra":0,"orden":1.5}""", "orden", "El cuerpo de la petición no es válido.")]
    [InlineData("""{"nombre":"Ok","precioExtra":0,"orden":"2"}""", "orden", "El cuerpo de la petición no es válido.")]
    public async Task DatosInvalidos_dan_400_por_campo(string cuerpo, string campo, string mensaje)
    {
        var respuesta = await PostJsonAsync(AdminDeA(), Ruta, cuerpo.Replace("Largo25", Largo25));

        await AssertValidacionAsync(respuesta, campo, mensaje);
        Assert.Empty(_fabrica.Opciones.Opciones);
    }

    [Fact(DisplayName = "011/RF-02: la validación (400) va antes que el 404 del grupo y el 409 del nombre")]
    public async Task Validacion_va_antes_que_404_y_409()
    {
        SembrarOpcion(_a.Id, _grupo.Id, "Huevo");

        var repetido = await PostJsonAsync(AdminDeA(), Ruta, """{"nombre":"Huevo","precioExtra":1.005,"orden":1}""");
        var sinGrupo = await PostJsonAsync(
            AdminDeA(), RutaDe(Guid.NewGuid()), """{"nombre":"Ok","precioExtra":-1,"orden":1}""");

        await AssertValidacionAsync(repetido, "precioExtra", "El costo extra debe tener como máximo 2 decimales");
        await AssertValidacionAsync(sinGrupo, "precioExtra", "El costo extra no puede ser negativo");
    }

    [Fact(DisplayName = "011/RF-03: un nombre repetido en el grupo da 409 y en otro grupo se acepta")]
    public async Task Nombre_repetido_da_409_en_nombre_y_en_otro_grupo_se_acepta()
    {
        SembrarOpcion(_a.Id, _grupo.Id, "Huevo");
        var otro = SembrarGrupo(_a.Id, "Salsas");

        var repetido = await PostJsonAsync(AdminDeA(), Ruta, """{"nombre":"  HUEVO ","precioExtra":0,"orden":2}""");

        Assert.Equal(HttpStatusCode.Conflict, repetido.StatusCode);
        Assert.Equal("application/problem+json", repetido.Content.Headers.ContentType?.MediaType);
        var raiz = await LeerAsync(repetido);
        Assert.Equal("Conflicto", raiz.GetProperty("title").GetString());
        var errores = raiz.GetProperty("errors");
        Assert.Equal(["nombre"], errores.EnumerateObject().Select(p => p.Name));
        Assert.Equal(
            ["Ya existe una opción con ese nombre en este grupo"],
            errores.GetProperty("nombre").EnumerateArray().Select(e => e.GetString()));
        Assert.Single(_fabrica.Opciones.Opciones);

        var enOtroGrupo = await PostJsonAsync(
            AdminDeA(), RutaDe(otro.Id), """{"nombre":"huevo","precioExtra":0,"orden":1}""");

        Assert.Equal(HttpStatusCode.Created, enOtroGrupo.StatusCode);
    }

    [Fact(DisplayName = "011/RF-04: GET lista por orden y nombre, con activas e inactivas")]
    public async Task Lista_ordenada_con_activas_e_inactivas_sin_eliminadas_ni_ajenas()
    {
        SembrarOpcion(_a.Id, _grupo.Id, "Tocino", 12m, 2);
        SembrarOpcion(_a.Id, _grupo.Id, "Aguacate", 5.25m, 2).Desactivar();
        SembrarOpcion(_a.Id, _grupo.Id, "Queso", 0m, 1);
        SembrarOpcion(_a.Id, _grupo.Id, "Borrada").Eliminar(DateTimeOffset.UtcNow);
        SembrarOpcion(_a.Id, SembrarGrupo(_a.Id, "Salsas").Id, "De otro grupo");

        var respuesta = await AdminDeA().GetAsync(Ruta);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var lista = (await LeerAsync(respuesta)).EnumerateArray().ToList();
        Assert.Equal(["Queso", "Aguacate", "Tocino"], lista.Select(e => e.GetProperty("nombre").GetString()));
        Assert.Equal([1, 2, 2], lista.Select(e => e.GetProperty("orden").GetInt32()));
        Assert.Equal([0m, 5.25m, 12m], lista.Select(e => e.GetProperty("precioExtra").GetDecimal()));
        Assert.Equal([true, false, true], lista.Select(e => e.GetProperty("activa").GetBoolean()));
        Assert.All(lista, e => Assert.Equal(_grupo.Id, e.GetProperty("grupoId").GetGuid()));
    }

    [Theory(DisplayName = "011/RF-05: un grupo inexistente, eliminado o de otro restaurante da 404 Grupo no encontrado")]
    [InlineData("inexistente", "POST")]
    [InlineData("inexistente", "GET")]
    [InlineData("eliminado", "POST")]
    [InlineData("eliminado", "GET")]
    [InlineData("ajeno", "POST")]
    [InlineData("ajeno", "GET")]
    public async Task Grupo_no_disponible_da_404(string caso, string metodo)
    {
        var eliminado = SembrarGrupo(_a.Id, "Borrado");
        eliminado.Eliminar(DateTimeOffset.UtcNow);
        var id = caso switch
        {
            "eliminado" => eliminado.Id,
            "ajeno" => SembrarGrupo(_b.Id, "Ajeno").Id,
            _ => Guid.NewGuid(),
        };
        var cliente = AdminDeA();

        var respuesta = metodo == "POST"
            ? await PostJsonAsync(cliente, RutaDe(id), """{"nombre":"Huevo","precioExtra":0,"orden":1}""")
            : await cliente.GetAsync(RutaDe(id));

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        var raiz = await LeerAsync(respuesta);
        Assert.Equal("No encontrado", raiz.GetProperty("title").GetString());
        Assert.Equal("Grupo no encontrado", raiz.GetProperty("detail").GetString());
        Assert.Empty(_fabrica.Opciones.Opciones);
    }

    [Theory(DisplayName = "011/RF-11: otros roles reciben 403")]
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
            ? await PostJsonAsync(cliente, Ruta, """{"nombre":"Huevo","precioExtra":0,"orden":1}""")
            : await cliente.GetAsync(Ruta);

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.Empty(_fabrica.Opciones.Opciones);
    }
}
