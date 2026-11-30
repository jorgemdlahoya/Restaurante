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

    private static Task<HttpResponseMessage> PutJsonAsync(HttpClient cliente, string ruta, string json) =>
        cliente.PutAsync(ruta, new StringContent(json, Encoding.UTF8, "application/json"));

    private static string RutaOpcion(Guid id) => $"/api/r/resto-a/opciones/{id}";

    [Fact(DisplayName = "011/RF-06: PUT guarda los cambios y la propia opción no cuenta como repetida")]
    public async Task Edicion_guarda_los_cambios_y_la_propia_opcion_no_cuenta_como_repetida()
    {
        var opcion = SembrarOpcion(_a.Id, _grupo.Id, "Huevo", 5m, 1);

        var respuesta = await PutJsonAsync(
            AdminDeA(), RutaOpcion(opcion.Id), """{"nombre":"  HUEVO ","precioExtra":10.5,"orden":3}""");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var raiz = await LeerAsync(respuesta);
        Assert.Equal(opcion.Id, raiz.GetProperty("id").GetGuid());
        Assert.Equal("HUEVO", raiz.GetProperty("nombre").GetString());
        Assert.Equal(10.5m, raiz.GetProperty("precioExtra").GetDecimal());
        Assert.Equal(3, raiz.GetProperty("orden").GetInt32());
        Assert.Equal("HUEVO", opcion.Nombre);
        Assert.Equal(10.50m, opcion.PrecioExtra);
        Assert.Equal(3, opcion.Orden);
    }

    [Theory(DisplayName = "011/RF-06: PUT valida nombre, costo extra y orden")]
    [InlineData("""{"nombre":"","precioExtra":0,"orden":1}""", "nombre", "El nombre es obligatorio")]
    [InlineData("""{"nombre":"Ok","precioExtra":1.005,"orden":1}""", "precioExtra", "El costo extra debe tener como máximo 2 decimales")]
    [InlineData("""{"nombre":"Ok","precioExtra":"10","orden":1}""", "precioExtra", "El cuerpo de la petición no es válido.")]
    [InlineData("""{"nombre":"Ok","precioExtra":0,"orden":0}""", "orden", "El orden debe ser un entero mayor o igual que 1")]
    public async Task Edicion_con_datos_invalidos_da_400_y_no_cambia_nada(string cuerpo, string campo, string mensaje)
    {
        var opcion = SembrarOpcion(_a.Id, _grupo.Id, "Huevo", 5m, 1);

        var respuesta = await PutJsonAsync(AdminDeA(), RutaOpcion(opcion.Id), cuerpo);

        await AssertValidacionAsync(respuesta, campo, mensaje);
        Assert.Equal("Huevo", opcion.Nombre);
        Assert.Equal(5m, opcion.PrecioExtra);
    }

    [Fact(DisplayName = "011/RF-06: PUT con el nombre de otra opción del grupo da 409 en nombre")]
    public async Task Edicion_con_nombre_repetido_da_409()
    {
        SembrarOpcion(_a.Id, _grupo.Id, "Queso");
        var opcion = SembrarOpcion(_a.Id, _grupo.Id, "Huevo");

        var respuesta = await PutJsonAsync(
            AdminDeA(), RutaOpcion(opcion.Id), """{"nombre":" QUESO","precioExtra":0,"orden":1}""");

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        var errores = (await LeerAsync(respuesta)).GetProperty("errors");
        Assert.Equal(
            ["Ya existe una opción con ese nombre en este grupo"],
            errores.GetProperty("nombre").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal("Huevo", opcion.Nombre);
    }

    [Fact(DisplayName = "011/RF-07: PUT estado desactiva y activa")]
    public async Task Estado_desactiva_y_activa()
    {
        var opcion = SembrarOpcion(_a.Id, _grupo.Id, "Huevo");

        var desactivada = await PutJsonAsync(AdminDeA(), $"{RutaOpcion(opcion.Id)}/estado", """{"activa":false}""");

        Assert.Equal(HttpStatusCode.OK, desactivada.StatusCode);
        Assert.False((await LeerAsync(desactivada)).GetProperty("activa").GetBoolean());
        Assert.False(opcion.Activa);

        var activada = await PutJsonAsync(AdminDeA(), $"{RutaOpcion(opcion.Id)}/estado", """{"activa":true}""");

        Assert.True((await LeerAsync(activada)).GetProperty("activa").GetBoolean());
        Assert.True(opcion.Activa);
    }

    [Theory(DisplayName = "011/RF-07: PUT estado sin activa da 400 El estado es obligatorio")]
    [InlineData("{}")]
    [InlineData("""{"activa":null}""")]
    public async Task Estado_sin_activa_da_400(string cuerpo)
    {
        var opcion = SembrarOpcion(_a.Id, _grupo.Id, "Huevo");

        var respuesta = await PutJsonAsync(AdminDeA(), $"{RutaOpcion(opcion.Id)}/estado", cuerpo);

        await AssertValidacionAsync(respuesta, "activa", "El estado es obligatorio");
        Assert.True(opcion.Activa);
    }

    [Theory(DisplayName = "011/RF-07: PUT estado con activa no booleana da 400 en activa")]
    [InlineData("""{"activa":"si"}""")]
    [InlineData("""{"activa":"true"}""")]
    public async Task Estado_no_booleano_da_400_en_activa(string cuerpo)
    {
        var opcion = SembrarOpcion(_a.Id, _grupo.Id, "Huevo");

        var respuesta = await PutJsonAsync(AdminDeA(), $"{RutaOpcion(opcion.Id)}/estado", cuerpo);

        await AssertValidacionAsync(respuesta, "activa", "El cuerpo de la petición no es válido.");
        Assert.True(opcion.Activa);
    }

    [Fact(DisplayName = "011/RF-08: DELETE responde 204, la quita de la lista y libera el nombre")]
    public async Task Eliminar_responde_204_la_quita_de_la_lista_y_libera_el_nombre()
    {
        var opcion = SembrarOpcion(_a.Id, _grupo.Id, "Huevo");

        var respuesta = await AdminDeA().DeleteAsync(RutaOpcion(opcion.Id));

        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
        Assert.NotNull(opcion.EliminadaEn);
        Assert.Empty((await LeerAsync(await AdminDeA().GetAsync(Ruta))).EnumerateArray());
        var nueva = await PostJsonAsync(AdminDeA(), Ruta, """{"nombre":"Huevo","precioExtra":0,"orden":1}""");
        Assert.Equal(HttpStatusCode.Created, nueva.StatusCode);
    }

    [Theory(DisplayName = "011/RF-09: una opción inexistente, eliminada, de un grupo eliminado o de otro restaurante da 404 Opción no encontrada")]
    [InlineData("inexistente")]
    [InlineData("eliminada")]
    [InlineData("grupo-eliminado")]
    [InlineData("ajena")]
    public async Task Opcion_no_disponible_da_404(string caso)
    {
        var eliminada = SembrarOpcion(_a.Id, _grupo.Id, "Borrada");
        eliminada.Eliminar(DateTimeOffset.UtcNow);
        var grupoEliminado = SembrarGrupo(_a.Id, "Borrado");
        var huerfana = SembrarOpcion(_a.Id, grupoEliminado.Id, "Huérfana");
        grupoEliminado.Eliminar(DateTimeOffset.UtcNow);
        var ajena = SembrarOpcion(_b.Id, SembrarGrupo(_b.Id, "Ajeno").Id, "Ajena");
        var id = caso switch
        {
            "eliminada" => eliminada.Id,
            "grupo-eliminado" => huerfana.Id,
            "ajena" => ajena.Id,
            _ => Guid.NewGuid(),
        };
        var cliente = AdminDeA();

        var editar = await PutJsonAsync(cliente, RutaOpcion(id), """{"nombre":"Nuevo","precioExtra":0,"orden":1}""");
        var estado = await PutJsonAsync(cliente, $"{RutaOpcion(id)}/estado", """{"activa":false}""");
        var eliminar = await cliente.DeleteAsync(RutaOpcion(id));

        foreach (var respuesta in new[] { editar, estado, eliminar })
        {
            Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
            var raiz = await LeerAsync(respuesta);
            Assert.Equal("No encontrado", raiz.GetProperty("title").GetString());
            Assert.Equal("Opción no encontrada", raiz.GetProperty("detail").GetString());
        }

        Assert.True(ajena.Activa);
        Assert.Null(ajena.EliminadaEn);
        Assert.Null(huerfana.EliminadaEn);
        Assert.Equal("Huérfana", huerfana.Nombre);
    }

    [Fact(DisplayName = "011/RF-10: eliminar un grupo elimina sus opciones y su nombre se puede usar en otro grupo")]
    public async Task Eliminar_un_grupo_elimina_sus_opciones()
    {
        var huevo = SembrarOpcion(_a.Id, _grupo.Id, "Huevo");
        var otro = SembrarGrupo(_a.Id, "Salsas");
        var picante = SembrarOpcion(_a.Id, otro.Id, "Picante");

        var respuesta = await AdminDeA().DeleteAsync($"/api/r/resto-a/grupos-modificadores/{_grupo.Id}");

        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
        Assert.NotNull(huevo.EliminadaEn);
        Assert.Null(picante.EliminadaEn);
        var enOtroGrupo = await PostJsonAsync(
            AdminDeA(), RutaDe(otro.Id), """{"nombre":"Huevo","precioExtra":0,"orden":2}""");
        Assert.Equal(HttpStatusCode.Created, enOtroGrupo.StatusCode);
    }

    [Theory(DisplayName = "011/RF-11: otros roles reciben 403 en PUT, estado y DELETE")]
    [InlineData(Rol.AdministradorSucursal)]
    [InlineData(Rol.Cajero)]
    [InlineData(Rol.Cocinero)]
    public async Task Otro_rol_recibe_403_al_editar_cambiar_el_estado_y_eliminar(Rol rol)
    {
        var opcion = SembrarOpcion(_a.Id, _grupo.Id, "Huevo", 5m);
        var cliente = ClienteComo(rol, _a.Id);

        var editar = await PutJsonAsync(cliente, RutaOpcion(opcion.Id), """{"nombre":"Nuevo","precioExtra":0,"orden":1}""");
        var estado = await PutJsonAsync(cliente, $"{RutaOpcion(opcion.Id)}/estado", """{"activa":false}""");
        var eliminar = await cliente.DeleteAsync(RutaOpcion(opcion.Id));

        Assert.All([editar, estado, eliminar], r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
        Assert.Equal("Huevo", opcion.Nombre);
        Assert.True(opcion.Activa);
        Assert.Null(opcion.EliminadaEn);
    }
}
