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

    private async Task<Guid> CrearOpcionAsync(HttpClient cliente, Guid grupoId, string nombre)
    {
        var respuesta = await PostJsonAsync(
            cliente, $"{RutaGrupo(grupoId)}/opciones", $$"""{"nombre":"{{nombre}}","precioExtra":0,"orden":1}""");
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await LeerAsync(respuesta)).GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> GrupoDelCatalogoAsync(HttpClient cliente, Guid id)
    {
        var lista = (await LeerAsync(await cliente.GetAsync(Ruta))).EnumerateArray();
        return lista.Single(e => e.GetProperty("id").GetGuid() == id);
    }

    [Fact(DisplayName = "011/RF-13: el catálogo incluye opciones activas y completo")]
    public async Task Catalogo_incluye_opciones_activas_y_completo()
    {
        var grupo = SembrarGrupo(_a.Id, "Guisos", 2, 2);
        var cliente = AdminDeA();
        var primera = await CrearOpcionAsync(cliente, grupo.Id, "Pollo");
        await CrearOpcionAsync(cliente, grupo.Id, "Res");

        var completo = await GrupoDelCatalogoAsync(cliente, grupo.Id);
        Assert.Equal(2, completo.GetProperty("opcionesActivas").GetInt32());
        Assert.True(completo.GetProperty("completo").GetBoolean());

        var desactivada = await PutJsonAsync(
            cliente, $"/api/r/resto-a/opciones/{primera}/estado", """{"activa":false}""");
        Assert.Equal(HttpStatusCode.OK, desactivada.StatusCode);

        var incompleto = await GrupoDelCatalogoAsync(cliente, grupo.Id);
        Assert.Equal(1, incompleto.GetProperty("opcionesActivas").GetInt32());
        Assert.False(incompleto.GetProperty("completo").GetBoolean());
    }

    [Fact(DisplayName = "011/RF-13: un grupo sin opciones sale incompleto")]
    public async Task Grupo_sin_opciones_sale_incompleto()
    {
        var grupo = SembrarGrupo(_a.Id, "Vacío", 0, 1);

        var dto = await GrupoDelCatalogoAsync(AdminDeA(), grupo.Id);

        Assert.Equal(0, dto.GetProperty("opcionesActivas").GetInt32());
        Assert.False(dto.GetProperty("completo").GetBoolean());
    }

    [Fact(DisplayName = "011/RF-13: las opciones inactivas o eliminadas no cuentan")]
    public async Task Opciones_inactivas_o_eliminadas_no_cuentan()
    {
        var grupo = SembrarGrupo(_a.Id, "Extras", 1, 2);
        var cliente = AdminDeA();
        await CrearOpcionAsync(cliente, grupo.Id, "Activa");
        var inactiva = await CrearOpcionAsync(cliente, grupo.Id, "Inactiva");
        var eliminada = await CrearOpcionAsync(cliente, grupo.Id, "Eliminada");
        await PutJsonAsync(cliente, $"/api/r/resto-a/opciones/{inactiva}/estado", """{"activa":false}""");
        var borrado = await cliente.DeleteAsync($"/api/r/resto-a/opciones/{eliminada}");
        Assert.Equal(HttpStatusCode.NoContent, borrado.StatusCode);

        var dto = await GrupoDelCatalogoAsync(cliente, grupo.Id);

        Assert.Equal(1, dto.GetProperty("opcionesActivas").GetInt32());
        Assert.True(dto.GetProperty("completo").GetBoolean());
    }

    [Fact(DisplayName = "011/RF-13: crear, editar y cambiar el estado de un grupo devuelven opcionesActivas y completo")]
    public async Task Crear_editar_y_cambiar_estado_devuelven_opciones_activas_y_completo()
    {
        var cliente = AdminDeA();
        var creado = await LeerAsync(await PostJsonAsync(cliente, Ruta, """{"nombre":"Salsas","minimo":1,"maximo":2}"""));
        Assert.Equal(0, creado.GetProperty("opcionesActivas").GetInt32());
        Assert.False(creado.GetProperty("completo").GetBoolean());
        var id = creado.GetProperty("id").GetGuid();
        await CrearOpcionAsync(cliente, id, "Verde");

        var editado = await LeerAsync(await PutJsonAsync(cliente, RutaGrupo(id), """{"nombre":"Salsas","minimo":1,"maximo":2}"""));
        Assert.Equal(1, editado.GetProperty("opcionesActivas").GetInt32());
        Assert.True(editado.GetProperty("completo").GetBoolean());

        var estado = await LeerAsync(await PutJsonAsync(cliente, $"{RutaGrupo(id)}/estado", """{"activo":false}"""));
        Assert.Equal(1, estado.GetProperty("opcionesActivas").GetInt32());
        Assert.True(estado.GetProperty("completo").GetBoolean());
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

    private static Task<HttpResponseMessage> PutJsonAsync(HttpClient cliente, string ruta, string json) =>
        cliente.PutAsync(ruta, new StringContent(json, Encoding.UTF8, "application/json"));

    private static string RutaGrupo(Guid id) => $"{Ruta}/{id}";

    [Fact(DisplayName = "009/RF-05: PUT guarda nombre y regla y el propio grupo no cuenta como repetido")]
    public async Task Editar_guarda_nombre_y_regla_y_el_propio_grupo_no_cuenta_como_repetido()
    {
        var grupo = SembrarGrupo(_a.Id, "Salsas", 0, 3);
        var taco = SembrarPlatillo(_a.Id, "Taco");
        _fabrica.Grupos.VinculosPlatillo.Add(GrupoPlatillo.Crear(_a.Id, grupo.Id, taco.Id, DateTimeOffset.UtcNow));

        var respuesta = await PutJsonAsync(AdminDeA(), RutaGrupo(grupo.Id), """{"nombre":"  SALSAS ","minimo":1,"maximo":2}""");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var raiz = await LeerAsync(respuesta);
        Assert.Equal(grupo.Id, raiz.GetProperty("id").GetGuid());
        Assert.Equal("SALSAS", raiz.GetProperty("nombre").GetString());
        Assert.Equal(1, raiz.GetProperty("minimo").GetInt32());
        Assert.Equal(2, raiz.GetProperty("maximo").GetInt32());
        Assert.True(raiz.GetProperty("esObligatorio").GetBoolean());
        Assert.Equal(1, raiz.GetProperty("platillosQueLoUsan").GetInt32());
        Assert.Equal("SALSAS", grupo.Nombre);
        Assert.Equal(1, grupo.Minimo);
        Assert.Equal(2, grupo.Maximo);
    }

    [Fact(DisplayName = "009/RF-05: PUT con el nombre de otro grupo da 409 en nombre")]
    public async Task Editar_con_nombre_de_otro_grupo_da_409_en_nombre()
    {
        SembrarGrupo(_a.Id, "Salsas");
        var extras = SembrarGrupo(_a.Id, "Extras");
        SembrarGrupo(_b.Id, "Otros");

        var respuesta = await PutJsonAsync(AdminDeA(), RutaGrupo(extras.Id), """{"nombre":"salsas","minimo":0,"maximo":2}""");

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        var raiz = await LeerAsync(respuesta);
        Assert.Equal("Conflicto", raiz.GetProperty("title").GetString());
        Assert.Equal(
            ["Ya existe un grupo con ese nombre"],
            raiz.GetProperty("errors").GetProperty("nombre").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal("Extras", extras.Nombre);

        var ajeno = await PutJsonAsync(AdminDeA(), RutaGrupo(extras.Id), """{"nombre":"otros","minimo":0,"maximo":2}""");

        Assert.Equal(HttpStatusCode.OK, ajeno.StatusCode);
    }

    [Theory(DisplayName = "009/RF-05: PUT valida nombre, mínimo y máximo antes que el 404 y el 409")]
    [InlineData("""{"nombre":"","minimo":0,"maximo":1}""", "nombre", "El nombre es obligatorio")]
    [InlineData("""{"nombre":"Ok","minimo":3,"maximo":2}""", "minimo", "El mínimo no puede ser mayor que el máximo")]
    [InlineData("""{"nombre":"Ok","minimo":1.5,"maximo":2}""", "minimo", "El cuerpo de la petición no es válido.")]
    [InlineData("""{"nombre":"Ok","minimo":0,"maximo":"3"}""", "maximo", "El cuerpo de la petición no es válido.")]
    public async Task Editar_con_datos_invalidos_da_400_por_campo(string cuerpo, string campo, string mensaje)
    {
        var grupo = SembrarGrupo(_a.Id, "Salsas");

        var respuesta = await PutJsonAsync(AdminDeA(), RutaGrupo(grupo.Id), cuerpo);
        var inexistente = await PutJsonAsync(AdminDeA(), RutaGrupo(Guid.NewGuid()), cuerpo);

        await AssertValidacionAsync(respuesta, campo, mensaje);
        await AssertValidacionAsync(inexistente, campo, mensaje);
        Assert.Equal("Salsas", grupo.Nombre);
    }

    [Fact(DisplayName = "009/RF-06: PUT estado desactiva y activa sin tocar los vínculos")]
    public async Task Estado_desactiva_y_activa_sin_tocar_los_vinculos()
    {
        var grupo = SembrarGrupo(_a.Id, "Salsas");
        var taco = SembrarPlatillo(_a.Id, "Taco");
        _fabrica.Grupos.VinculosPlatillo.Add(GrupoPlatillo.Crear(_a.Id, grupo.Id, taco.Id, DateTimeOffset.UtcNow));

        var desactivado = await PutJsonAsync(AdminDeA(), $"{RutaGrupo(grupo.Id)}/estado", """{"activo":false}""");

        Assert.Equal(HttpStatusCode.OK, desactivado.StatusCode);
        var raiz = await LeerAsync(desactivado);
        Assert.False(raiz.GetProperty("activo").GetBoolean());
        Assert.Equal(1, raiz.GetProperty("platillosQueLoUsan").GetInt32());
        Assert.False(grupo.Activo);
        Assert.Single(_fabrica.Grupos.VinculosPlatillo);

        var activado = await PutJsonAsync(AdminDeA(), $"{RutaGrupo(grupo.Id)}/estado", """{"activo":true}""");

        Assert.True((await LeerAsync(activado)).GetProperty("activo").GetBoolean());
        Assert.True(grupo.Activo);
    }

    [Theory(DisplayName = "009/RF-06: PUT estado sin activo da 400 El estado es obligatorio")]
    [InlineData("{}")]
    [InlineData("""{"activo":null}""")]
    public async Task Estado_sin_activo_da_400(string cuerpo)
    {
        var grupo = SembrarGrupo(_a.Id, "Salsas");

        var respuesta = await PutJsonAsync(AdminDeA(), $"{RutaGrupo(grupo.Id)}/estado", cuerpo);

        await AssertValidacionAsync(respuesta, "activo", "El estado es obligatorio");
        Assert.True(grupo.Activo);
    }

    [Theory(DisplayName = "009/RF-06: PUT estado con activo no booleano da 400 en activo")]
    [InlineData("""{"activo":"si"}""")]
    [InlineData("""{"activo":"true"}""")]
    public async Task Estado_no_booleano_da_400_en_activo(string cuerpo)
    {
        var grupo = SembrarGrupo(_a.Id, "Salsas");

        var respuesta = await PutJsonAsync(AdminDeA(), $"{RutaGrupo(grupo.Id)}/estado", cuerpo);

        await AssertValidacionAsync(respuesta, "activo", "El cuerpo de la petición no es válido.");
        Assert.True(grupo.Activo);
    }

    [Fact(DisplayName = "009/RF-07: DELETE de un grupo sin vínculos responde 204, sale de la lista y libera el nombre")]
    public async Task Eliminar_sin_vinculos_responde_204_sale_de_la_lista_y_libera_el_nombre()
    {
        var grupo = SembrarGrupo(_a.Id, "Salsas");

        var respuesta = await AdminDeA().DeleteAsync(RutaGrupo(grupo.Id));

        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
        Assert.NotNull(grupo.EliminadaEn);
        Assert.Empty((await LeerAsync(await AdminDeA().GetAsync(Ruta))).EnumerateArray());
        var nuevo = await PostJsonAsync(AdminDeA(), Ruta, """{"nombre":"Salsas","minimo":0,"maximo":2}""");
        Assert.Equal(HttpStatusCode.Created, nuevo.StatusCode);
    }

    [Theory(DisplayName = "009/RF-08: DELETE de un grupo en uso responde 409 y no lo elimina")]
    [InlineData("platillo")]
    [InlineData("variante")]
    public async Task Eliminar_en_uso_responde_409_y_no_lo_elimina(string vinculo)
    {
        var grupo = SembrarGrupo(_a.Id, "Salsas");
        var taco = SembrarPlatillo(_a.Id, "Taco");
        var variante = Variante.Crear(_a.Id, taco.Id, new DatosVariante("Grande", 10m, null), DateTimeOffset.UtcNow);
        _fabrica.Variantes.Variantes.Add(variante);
        if (vinculo == "platillo")
        {
            _fabrica.Grupos.VinculosPlatillo.Add(GrupoPlatillo.Crear(_a.Id, grupo.Id, taco.Id, DateTimeOffset.UtcNow));
        }
        else
        {
            _fabrica.Grupos.VinculosVariante.Add(GrupoVariante.Crear(_a.Id, grupo.Id, variante.Id, DateTimeOffset.UtcNow));
        }

        var respuesta = await AdminDeA().DeleteAsync(RutaGrupo(grupo.Id));

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        var raiz = await LeerAsync(respuesta);
        Assert.Equal("Conflicto", raiz.GetProperty("title").GetString());
        Assert.Equal("El grupo está en uso: desvincúlalo primero o desactívalo", raiz.GetProperty("detail").GetString());
        Assert.Null(grupo.EliminadaEn);
    }

    [Theory(DisplayName = "009/RF-09: un id inexistente, eliminado o de otro restaurante da 404 Grupo no encontrado")]
    [InlineData("inexistente")]
    [InlineData("eliminado")]
    [InlineData("ajeno")]
    public async Task Grupo_no_disponible_da_404(string caso)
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

        var editar = await PutJsonAsync(cliente, RutaGrupo(id), """{"nombre":"Nuevo","minimo":0,"maximo":2}""");
        var estado = await PutJsonAsync(cliente, $"{RutaGrupo(id)}/estado", """{"activo":false}""");
        var eliminar = await cliente.DeleteAsync(RutaGrupo(id));

        foreach (var respuesta in new[] { editar, estado, eliminar })
        {
            Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
            var raiz = await LeerAsync(respuesta);
            Assert.Equal("No encontrado", raiz.GetProperty("title").GetString());
            Assert.Equal("Grupo no encontrado", raiz.GetProperty("detail").GetString());
        }

        Assert.All(_fabrica.Grupos.Grupos.Where(g => g.Id == id), g => Assert.True(g.Activo));
    }

    [Fact(DisplayName = "009/RF-18: editar, cambiar el estado y eliminar exigen administrador_general")]
    public async Task Editar_estado_y_eliminar_con_otro_rol_dan_403()
    {
        var grupo = SembrarGrupo(_a.Id, "Salsas");
        var cajero = ClienteComo(Rol.Cajero, _a.Id);

        var editar = await PutJsonAsync(cajero, RutaGrupo(grupo.Id), """{"nombre":"Nuevo","minimo":0,"maximo":2}""");
        var estado = await PutJsonAsync(cajero, $"{RutaGrupo(grupo.Id)}/estado", """{"activo":false}""");
        var eliminar = await cajero.DeleteAsync(RutaGrupo(grupo.Id));

        Assert.All([editar, estado, eliminar], r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
        Assert.Equal("Salsas", grupo.Nombre);
        Assert.True(grupo.Activo);
        Assert.Null(grupo.EliminadaEn);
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
