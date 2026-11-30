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
public sealed class VinculosEndpointsTests : IDisposable
{
    private readonly FabricaApi _fabrica = new();
    private readonly RestauranteEntidad _a;
    private readonly RestauranteEntidad _b;

    public VinculosEndpointsTests()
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

    private static string RutaPlatillo(Guid id) => $"/api/r/resto-a/platillos/{id}/grupos-modificadores";

    private static string RutaVariante(Guid id) => $"/api/r/resto-a/variantes/{id}/grupos-modificadores";

    private static Task<HttpResponseMessage> PostAsync(HttpClient cliente, string ruta, string json) =>
        cliente.PostAsync(ruta, new StringContent(json, Encoding.UTF8, "application/json"));

    private static Task<HttpResponseMessage> VincularAsync(HttpClient cliente, string ruta, Guid grupoId) =>
        PostAsync(cliente, ruta, $$"""{"grupoId":"{{grupoId}}"}""");

    private static async Task AssertProblemaAsync(
        HttpResponseMessage respuesta, HttpStatusCode estado, string titulo, string detalle)
    {
        Assert.Equal(estado, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(titulo, json.RootElement.GetProperty("title").GetString());
        Assert.Equal(detalle, json.RootElement.GetProperty("detail").GetString());
    }

    private GrupoModificadores SembrarGrupo(Guid restauranteId, string nombre = "Salsas")
    {
        var grupo = GrupoModificadores.Crear(
            restauranteId, new DatosGrupoModificadores(nombre, 0, 3), DateTimeOffset.UtcNow);
        _fabrica.Grupos.Grupos.Add(grupo);
        return grupo;
    }

    private Platillo SembrarPlatillo(Guid restauranteId, string nombre = "Tacos")
    {
        var platillo = Platillo.Crear(
            restauranteId, Guid.NewGuid(), new DatosPlatillo(nombre, null, null, 1, []), DateTimeOffset.UtcNow);
        _fabrica.Platillos.Platillos.Add(platillo);
        return platillo;
    }

    private Variante SembrarVariante(Guid restauranteId, Guid platilloId, string nombre = "Chica")
    {
        var variante = Variante.Crear(
            restauranteId, platilloId, new DatosVariante(nombre, 10m, null), DateTimeOffset.UtcNow);
        _fabrica.Variantes.Variantes.Add(variante);
        return variante;
    }

    [Fact(DisplayName = "009/RF-10: vincular a un platillo responde 201 y el grupo aplica al platillo")]
    public async Task Vincular_a_platillo_responde_201()
    {
        var platillo = SembrarPlatillo(_a.Id);
        var grupo = SembrarGrupo(_a.Id);

        var respuesta = await VincularAsync(AdminDeA(), RutaPlatillo(platillo.Id), grupo.Id);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.Equal(0, respuesta.Content.Headers.ContentLength ?? 0);
        var vinculo = Assert.Single(_fabrica.Grupos.VinculosPlatillo);
        Assert.Equal((_a.Id, grupo.Id, platillo.Id), (vinculo.RestauranteId, vinculo.GrupoId, vinculo.PlatilloId));
        Assert.Empty(_fabrica.Grupos.VinculosVariante);
    }

    [Fact(DisplayName = "009/RF-10: vincular al platillo absorbe los vínculos de sus variantes")]
    public async Task Vincular_al_platillo_absorbe_las_variantes()
    {
        var platillo = SembrarPlatillo(_a.Id);
        var v1 = SembrarVariante(_a.Id, platillo.Id, "Chica");
        var v2 = SembrarVariante(_a.Id, platillo.Id, "Grande");
        var grupo = SembrarGrupo(_a.Id);
        _fabrica.Grupos.VinculosVariante.Add(GrupoVariante.Crear(_a.Id, grupo.Id, v1.Id, DateTimeOffset.UtcNow));
        _fabrica.Grupos.VinculosVariante.Add(GrupoVariante.Crear(_a.Id, grupo.Id, v2.Id, DateTimeOffset.UtcNow));

        var respuesta = await VincularAsync(AdminDeA(), RutaPlatillo(platillo.Id), grupo.Id);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.Single(_fabrica.Grupos.VinculosPlatillo);
        Assert.Empty(_fabrica.Grupos.VinculosVariante);
    }

    [Fact(DisplayName = "009/RF-11: vincular a una variante responde 201 sólo para esa variante")]
    public async Task Vincular_a_variante_responde_201()
    {
        var platillo = SembrarPlatillo(_a.Id);
        var variante = SembrarVariante(_a.Id, platillo.Id);
        SembrarVariante(_a.Id, platillo.Id, "Grande");
        var grupo = SembrarGrupo(_a.Id);

        var respuesta = await VincularAsync(AdminDeA(), RutaVariante(variante.Id), grupo.Id);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.Equal(0, respuesta.Content.Headers.ContentLength ?? 0);
        var vinculo = Assert.Single(_fabrica.Grupos.VinculosVariante);
        Assert.Equal((_a.Id, grupo.Id, variante.Id), (vinculo.RestauranteId, vinculo.GrupoId, vinculo.VarianteId));
        Assert.Empty(_fabrica.Grupos.VinculosPlatillo);
    }

    [Fact(DisplayName = "009/RF-12: vincular dos veces al mismo destino da 409 El grupo ya está vinculado")]
    public async Task Vincular_dos_veces_da_409()
    {
        var platillo = SembrarPlatillo(_a.Id);
        var variante = SembrarVariante(_a.Id, platillo.Id);
        var otro = SembrarPlatillo(_a.Id, "Tortas");
        var otraVariante = SembrarVariante(_a.Id, otro.Id);
        var grupo = SembrarGrupo(_a.Id);
        var cliente = AdminDeA();
        Assert.Equal(HttpStatusCode.Created, (await VincularAsync(cliente, RutaPlatillo(platillo.Id), grupo.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await VincularAsync(cliente, RutaVariante(otraVariante.Id), grupo.Id)).StatusCode);

        var enPlatillo = await VincularAsync(cliente, RutaPlatillo(platillo.Id), grupo.Id);
        var enVariante = await VincularAsync(cliente, RutaVariante(otraVariante.Id), grupo.Id);

        await AssertProblemaAsync(enPlatillo, HttpStatusCode.Conflict, "Conflicto", "El grupo ya está vinculado");
        await AssertProblemaAsync(enVariante, HttpStatusCode.Conflict, "Conflicto", "El grupo ya está vinculado");
        Assert.Single(_fabrica.Grupos.VinculosPlatillo);
        Assert.Single(_fabrica.Grupos.VinculosVariante);
        Assert.DoesNotContain(_fabrica.Grupos.VinculosVariante, v => v.VarianteId == variante.Id);
    }

    [Fact(DisplayName = "009/RF-12: vincular a una variante un grupo de su platillo da 409 El grupo ya aplica a todo el platillo")]
    public async Task Grupo_del_platillo_no_se_vincula_a_la_variante()
    {
        var platillo = SembrarPlatillo(_a.Id);
        var variante = SembrarVariante(_a.Id, platillo.Id);
        var grupo = SembrarGrupo(_a.Id);
        var cliente = AdminDeA();
        await VincularAsync(cliente, RutaPlatillo(platillo.Id), grupo.Id);

        var respuesta = await VincularAsync(cliente, RutaVariante(variante.Id), grupo.Id);

        await AssertProblemaAsync(respuesta, HttpStatusCode.Conflict, "Conflicto", "El grupo ya aplica a todo el platillo");
        Assert.Empty(_fabrica.Grupos.VinculosVariante);
    }

    [Theory(DisplayName = "009/RF-13: grupoId ausente da 400 y destinos o grupos inexistentes dan 404")]
    [InlineData("platillo", "sin-cuerpo-grupo", 400, "El grupo es obligatorio")]
    [InlineData("platillo", "grupo-nulo", 400, "El grupo es obligatorio")]
    [InlineData("platillo", "grupo-vacio", 400, "El grupo es obligatorio")]
    [InlineData("variante", "sin-cuerpo-grupo", 400, "El grupo es obligatorio")]
    [InlineData("variante", "grupo-vacio", 400, "El grupo es obligatorio")]
    [InlineData("platillo", "platillo-ajeno", 404, "Platillo no encontrado")]
    [InlineData("platillo", "platillo-inexistente", 404, "Platillo no encontrado")]
    [InlineData("variante", "variante-eliminada", 404, "Variante no encontrada")]
    [InlineData("variante", "variante-de-platillo-eliminado", 404, "Variante no encontrada")]
    [InlineData("platillo", "grupo-eliminado", 404, "Grupo no encontrado")]
    [InlineData("variante", "grupo-eliminado", 404, "Grupo no encontrado")]
    [InlineData("platillo", "grupo-ajeno", 404, "Grupo no encontrado")]
    public async Task Peticion_invalida_o_no_encontrada(string destino, string caso, int estado, string mensaje)
    {
        var platillo = SembrarPlatillo(_a.Id);
        var variante = SembrarVariante(_a.Id, platillo.Id);
        var grupo = SembrarGrupo(_a.Id);
        var grupoEliminado = SembrarGrupo(_a.Id, "Borrado");
        grupoEliminado.Eliminar(DateTimeOffset.UtcNow);
        var grupoAjeno = SembrarGrupo(_b.Id, "Ajeno");
        var platilloAjeno = SembrarPlatillo(_b.Id);
        var varianteEliminada = SembrarVariante(_a.Id, platillo.Id, "Borrada");
        varianteEliminada.Eliminar(DateTimeOffset.UtcNow);
        var platilloEliminado = SembrarPlatillo(_a.Id, "Viejo");
        var varianteDePlatilloEliminado = SembrarVariante(_a.Id, platilloEliminado.Id, "Huérfana");
        platilloEliminado.Eliminar(DateTimeOffset.UtcNow);

        var (idDestino, cuerpo) = caso switch
        {
            "sin-cuerpo-grupo" => ((Guid?)null, "{}"),
            "grupo-nulo" => (null, """{"grupoId":null}"""),
            "grupo-vacio" => (null, $$"""{"grupoId":"{{Guid.Empty}}"}"""),
            "platillo-ajeno" => (platilloAjeno.Id, $$"""{"grupoId":"{{grupo.Id}}"}"""),
            "platillo-inexistente" => (Guid.NewGuid(), $$"""{"grupoId":"{{grupo.Id}}"}"""),
            "variante-eliminada" => (varianteEliminada.Id, $$"""{"grupoId":"{{grupo.Id}}"}"""),
            "variante-de-platillo-eliminado" => (varianteDePlatilloEliminado.Id, $$"""{"grupoId":"{{grupo.Id}}"}"""),
            "grupo-eliminado" => (null, $$"""{"grupoId":"{{grupoEliminado.Id}}"}"""),
            "grupo-ajeno" => (null, $$"""{"grupoId":"{{grupoAjeno.Id}}"}"""),
            _ => throw new InvalidOperationException(caso),
        };
        var ruta = destino == "platillo"
            ? RutaPlatillo(idDestino ?? platillo.Id)
            : RutaVariante(idDestino ?? variante.Id);

        var respuesta = await PostAsync(AdminDeA(), ruta, cuerpo);

        if (estado == 400)
        {
            await AssertValidacionAsync(respuesta, "grupoId", mensaje);
        }
        else
        {
            await AssertProblemaAsync(respuesta, HttpStatusCode.NotFound, "No encontrado", mensaje);
        }

        Assert.Empty(_fabrica.Grupos.VinculosPlatillo);
        Assert.Empty(_fabrica.Grupos.VinculosVariante);
    }

    [Fact(DisplayName = "009/RF-13: un grupoId con formato inválido da 400 con el mensaje de cuerpo inválido")]
    public async Task Formato_invalido_da_400()
    {
        var platillo = SembrarPlatillo(_a.Id);

        var respuesta = await PostAsync(AdminDeA(), RutaPlatillo(platillo.Id), """{"grupoId":"no-es-un-guid"}""");

        await AssertValidacionAsync(respuesta, null, "El cuerpo de la petición no es válido.");
        Assert.Empty(_fabrica.Grupos.VinculosPlatillo);
    }

    [Fact(DisplayName = "009/RF-13: un grupo inactivo sí se puede vincular")]
    public async Task Grupo_inactivo_se_vincula()
    {
        var platillo = SembrarPlatillo(_a.Id);
        var variante = SembrarVariante(_a.Id, platillo.Id);
        var grupo = SembrarGrupo(_a.Id);
        grupo.Desactivar();
        var otro = SembrarPlatillo(_a.Id, "Tortas");
        var cliente = AdminDeA();

        var enPlatillo = await VincularAsync(cliente, RutaPlatillo(otro.Id), grupo.Id);
        var enVariante = await VincularAsync(cliente, RutaVariante(variante.Id), grupo.Id);

        Assert.Equal(HttpStatusCode.Created, enPlatillo.StatusCode);
        Assert.Equal(HttpStatusCode.Created, enVariante.StatusCode);
    }

    [Fact(DisplayName = "009/RF-14: desvincular responde 204 y un vínculo inexistente da 404 Vínculo no encontrado")]
    public async Task Desvincular_responde_204_y_404()
    {
        var platillo = SembrarPlatillo(_a.Id);
        var variante = SembrarVariante(_a.Id, platillo.Id);
        var otro = SembrarPlatillo(_a.Id, "Tortas");
        var otraVariante = SembrarVariante(_a.Id, otro.Id);
        var grupo = SembrarGrupo(_a.Id);
        var cliente = AdminDeA();
        await VincularAsync(cliente, RutaPlatillo(platillo.Id), grupo.Id);
        await VincularAsync(cliente, RutaVariante(otraVariante.Id), grupo.Id);

        var quitaPlatillo = await cliente.DeleteAsync($"{RutaPlatillo(platillo.Id)}/{grupo.Id}");
        var quitaVariante = await cliente.DeleteAsync($"{RutaVariante(otraVariante.Id)}/{grupo.Id}");
        var otraVezPlatillo = await cliente.DeleteAsync($"{RutaPlatillo(platillo.Id)}/{grupo.Id}");
        var otraVezVariante = await cliente.DeleteAsync($"{RutaVariante(variante.Id)}/{grupo.Id}");
        var destinoInexistente = await cliente.DeleteAsync($"{RutaPlatillo(Guid.NewGuid())}/{grupo.Id}");

        Assert.Equal(HttpStatusCode.NoContent, quitaPlatillo.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, quitaVariante.StatusCode);
        Assert.Empty(_fabrica.Grupos.VinculosPlatillo);
        Assert.Empty(_fabrica.Grupos.VinculosVariante);
        await AssertProblemaAsync(otraVezPlatillo, HttpStatusCode.NotFound, "No encontrado", "Vínculo no encontrado");
        await AssertProblemaAsync(otraVezVariante, HttpStatusCode.NotFound, "No encontrado", "Vínculo no encontrado");
        await AssertProblemaAsync(destinoInexistente, HttpStatusCode.NotFound, "No encontrado", "Platillo no encontrado");
    }

    [Theory(DisplayName = "009/RF-18: otros roles reciben 403 al vincular y desvincular")]
    [InlineData(Rol.AdministradorSucursal)]
    [InlineData(Rol.Cajero)]
    [InlineData(Rol.Cocinero)]
    public async Task Otro_rol_recibe_403(Rol rol)
    {
        var platillo = SembrarPlatillo(_a.Id);
        var variante = SembrarVariante(_a.Id, platillo.Id);
        var grupo = SembrarGrupo(_a.Id);
        _fabrica.Grupos.VinculosPlatillo.Add(GrupoPlatillo.Crear(_a.Id, grupo.Id, platillo.Id, DateTimeOffset.UtcNow));
        var cliente = ClienteComo(rol, _a.Id);

        var respuestas = new[]
        {
            await VincularAsync(cliente, RutaPlatillo(platillo.Id), grupo.Id),
            await VincularAsync(cliente, RutaVariante(variante.Id), grupo.Id),
            await cliente.DeleteAsync($"{RutaPlatillo(platillo.Id)}/{grupo.Id}"),
            await cliente.DeleteAsync($"{RutaVariante(variante.Id)}/{grupo.Id}"),
        };

        Assert.All(respuestas, r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
        Assert.Single(_fabrica.Grupos.VinculosPlatillo);
        Assert.Empty(_fabrica.Grupos.VinculosVariante);
    }

    private static async Task<JsonElement> LeerAsync(HttpResponseMessage respuesta)
    {
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    private static string[] Nombres(JsonElement lista) =>
        lista.EnumerateArray().Select(g => g.GetProperty("nombre").GetString()!).ToArray();

    [Fact(DisplayName = "009/RF-16: GET de platillo devuelve sus grupos y los de cada variante")]
    public async Task Get_de_platillo_devuelve_sus_grupos_y_los_de_cada_variante()
    {
        var platillo = SembrarPlatillo(_a.Id);
        var chica = SembrarVariante(_a.Id, platillo.Id, "Chica");
        var grande = SembrarVariante(_a.Id, platillo.Id, "Grande");
        var salsas = SembrarGrupo(_a.Id);
        var tamano = SembrarGrupo(_a.Id, "Tamaño");
        var cliente = AdminDeA();
        await VincularAsync(cliente, RutaPlatillo(platillo.Id), salsas.Id);
        await VincularAsync(cliente, RutaVariante(chica.Id), tamano.Id);

        var cuerpo = await LeerAsync(await cliente.GetAsync(RutaPlatillo(platillo.Id)));

        Assert.Equal(["Salsas"], Nombres(cuerpo.GetProperty("platillo")));
        var variantes = cuerpo.GetProperty("variantes").EnumerateArray().ToArray();
        Assert.Equal(2, variantes.Length);
        Assert.Equal(chica.Id, variantes[0].GetProperty("varianteId").GetGuid());
        Assert.Equal("Chica", variantes[0].GetProperty("nombre").GetString());
        Assert.Equal(["Tamaño"], Nombres(variantes[0].GetProperty("grupos")));
        Assert.Equal(grande.Id, variantes[1].GetProperty("varianteId").GetGuid());
        Assert.Equal(JsonValueKind.Array, variantes[1].GetProperty("grupos").ValueKind);
        Assert.Equal(0, variantes[1].GetProperty("grupos").GetArrayLength());
        var primero = cuerpo.GetProperty("platillo")[0];
        Assert.Equal(1, primero.GetProperty("platillosQueLoUsan").GetInt32());
        Assert.Equal(salsas.Id, primero.GetProperty("id").GetGuid());
    }

    [Fact(DisplayName = "011/RF-13: los grupos de un platillo y de una variante también llevan opcionesActivas y completo")]
    public async Task Grupos_de_platillo_y_variante_llevan_opciones_activas_y_completo()
    {
        var platillo = SembrarPlatillo(_a.Id);
        var variante = SembrarVariante(_a.Id, platillo.Id);
        var delPlatillo = SembrarGrupo(_a.Id, "Salsas");
        var propio = SembrarGrupo(_a.Id, "Tamaño");
        _fabrica.Opciones.Opciones.Add(OpcionModificador.Crear(
            _a.Id, delPlatillo.Id, new DatosOpcionModificador("Verde", 0m, 1), DateTimeOffset.UtcNow));
        var cliente = AdminDeA();
        await VincularAsync(cliente, RutaPlatillo(platillo.Id), delPlatillo.Id);
        await VincularAsync(cliente, RutaVariante(variante.Id), propio.Id);

        var cuerpoPlatillo = await LeerAsync(await cliente.GetAsync(RutaPlatillo(platillo.Id)));
        var grupoPlatillo = cuerpoPlatillo.GetProperty("platillo")[0];
        Assert.Equal(1, grupoPlatillo.GetProperty("opcionesActivas").GetInt32());
        Assert.True(grupoPlatillo.GetProperty("completo").GetBoolean());
        var grupoVariante = cuerpoPlatillo.GetProperty("variantes")[0].GetProperty("grupos")[0];
        Assert.Equal(0, grupoVariante.GetProperty("opcionesActivas").GetInt32());
        Assert.False(grupoVariante.GetProperty("completo").GetBoolean());

        var cuerpoVariante = await LeerAsync(await cliente.GetAsync(RutaVariante(variante.Id)));
        Assert.Equal([1, 0], cuerpoVariante.EnumerateArray().Select(g => g.GetProperty("opcionesActivas").GetInt32()));
        Assert.Equal([true, false], cuerpoVariante.EnumerateArray().Select(g => g.GetProperty("completo").GetBoolean()));
    }

    [Fact(DisplayName = "009/RF-17: GET de variante devuelve primero los del platillo y después los propios")]
    public async Task Get_de_variante_devuelve_primero_los_del_platillo()
    {
        var platillo = SembrarPlatillo(_a.Id);
        var variante = SembrarVariante(_a.Id, platillo.Id);
        var propio = SembrarGrupo(_a.Id, "Aderezos");
        var delPlatillo = SembrarGrupo(_a.Id, "Salsas");
        var cliente = AdminDeA();
        await VincularAsync(cliente, RutaVariante(variante.Id), propio.Id);
        await VincularAsync(cliente, RutaPlatillo(platillo.Id), delPlatillo.Id);

        var cuerpo = await LeerAsync(await cliente.GetAsync(RutaVariante(variante.Id)));

        Assert.Equal(["Salsas", "Aderezos"], Nombres(cuerpo));
    }

    [Fact(DisplayName = "009/RF-17: el grupo de una variante sólo aparece al consultar esa variante")]
    public async Task Grupo_de_una_variante_solo_aparece_en_esa_variante()
    {
        var platillo = SembrarPlatillo(_a.Id);
        var chica = SembrarVariante(_a.Id, platillo.Id, "Chica");
        var grande = SembrarVariante(_a.Id, platillo.Id, "Grande");
        var grupo = SembrarGrupo(_a.Id);
        var cliente = AdminDeA();
        await VincularAsync(cliente, RutaVariante(chica.Id), grupo.Id);

        var deChica = await LeerAsync(await cliente.GetAsync(RutaVariante(chica.Id)));
        var deGrande = await LeerAsync(await cliente.GetAsync(RutaVariante(grande.Id)));
        var delPlatillo = await LeerAsync(await cliente.GetAsync(RutaPlatillo(platillo.Id)));

        Assert.Equal(["Salsas"], Nombres(deChica));
        Assert.Equal(0, deGrande.GetArrayLength());
        Assert.Equal(0, delPlatillo.GetProperty("platillo").GetArrayLength());
    }

    [Fact(DisplayName = "009/RF-16: los GET dan 404 para destinos inexistentes o de otro restaurante")]
    public async Task Get_da_404_para_destinos_no_disponibles()
    {
        var cliente = AdminDeA();
        var platilloB = SembrarPlatillo(_b.Id);
        var varianteB = SembrarVariante(_b.Id, platilloB.Id);

        await AssertProblemaAsync(await cliente.GetAsync(RutaPlatillo(Guid.NewGuid())),
            HttpStatusCode.NotFound, "No encontrado", "Platillo no encontrado");
        await AssertProblemaAsync(await cliente.GetAsync(RutaPlatillo(platilloB.Id)),
            HttpStatusCode.NotFound, "No encontrado", "Platillo no encontrado");
        await AssertProblemaAsync(await cliente.GetAsync(RutaVariante(Guid.NewGuid())),
            HttpStatusCode.NotFound, "No encontrado", "Variante no encontrada");
        await AssertProblemaAsync(await cliente.GetAsync(RutaVariante(varianteB.Id)),
            HttpStatusCode.NotFound, "No encontrado", "Variante no encontrada");
    }

    [Fact(DisplayName = "009/RF-15: eliminar un platillo quita sus vínculos y los de sus variantes")]
    public async Task Eliminar_platillo_quita_sus_vinculos_y_el_grupo_se_puede_eliminar()
    {
        var platillo = SembrarPlatillo(_a.Id);
        var variante = SembrarVariante(_a.Id, platillo.Id);
        var enPlatillo = SembrarGrupo(_a.Id);
        var enVariante = SembrarGrupo(_a.Id, "Extras");
        var cliente = AdminDeA();
        await VincularAsync(cliente, RutaPlatillo(platillo.Id), enPlatillo.Id);
        await VincularAsync(cliente, RutaVariante(variante.Id), enVariante.Id);

        var eliminado = await cliente.DeleteAsync($"/api/r/resto-a/platillos/{platillo.Id}");

        Assert.Equal(HttpStatusCode.NoContent, eliminado.StatusCode);
        Assert.Empty(_fabrica.Grupos.VinculosPlatillo);
        Assert.Empty(_fabrica.Grupos.VinculosVariante);
        foreach (var grupo in new[] { enPlatillo, enVariante })
        {
            var respuesta = await cliente.DeleteAsync($"/api/r/resto-a/grupos-modificadores/{grupo.Id}");
            Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
        }
    }

    [Fact(DisplayName = "009/RF-15: eliminar una variante quita sus vínculos; la única variante da 409 y no cambia nada")]
    public async Task Eliminar_variante_quita_sus_vinculos()
    {
        var platillo = SembrarPlatillo(_a.Id);
        var chica = SembrarVariante(_a.Id, platillo.Id, "Chica");
        var grande = SembrarVariante(_a.Id, platillo.Id, "Grande");
        var grupo = SembrarGrupo(_a.Id);
        var cliente = AdminDeA();
        await VincularAsync(cliente, RutaVariante(chica.Id), grupo.Id);
        await VincularAsync(cliente, RutaVariante(grande.Id), grupo.Id);

        var eliminada = await cliente.DeleteAsync($"/api/r/resto-a/variantes/{chica.Id}");

        Assert.Equal(HttpStatusCode.NoContent, eliminada.StatusCode);
        Assert.Equal(grande.Id, Assert.Single(_fabrica.Grupos.VinculosVariante).VarianteId);

        var unica = await cliente.DeleteAsync($"/api/r/resto-a/variantes/{grande.Id}");

        Assert.Equal(HttpStatusCode.Conflict, unica.StatusCode);
        Assert.Single(_fabrica.Grupos.VinculosVariante);
    }

    [Fact(DisplayName = "009/RNF-01: no se vincula un grupo del restaurante A a un platillo del B")]
    public async Task No_se_vincula_entre_restaurantes()
    {
        var platilloB = SembrarPlatillo(_b.Id);
        var varianteB = SembrarVariante(_b.Id, platilloB.Id);
        var grupoA = SembrarGrupo(_a.Id);
        var grupoB = SembrarGrupo(_b.Id, "De B");
        var cliente = AdminDeA();

        var platilloDeB = await VincularAsync(cliente, RutaPlatillo(platilloB.Id), grupoA.Id);
        var varianteDeB = await VincularAsync(cliente, RutaVariante(varianteB.Id), grupoA.Id);
        var grupoDeB = await VincularAsync(cliente, RutaPlatillo(SembrarPlatillo(_a.Id).Id), grupoB.Id);

        Assert.All([platilloDeB, varianteDeB, grupoDeB], r => Assert.Equal(HttpStatusCode.NotFound, r.StatusCode));
        Assert.Empty(_fabrica.Grupos.VinculosPlatillo);
        Assert.Empty(_fabrica.Grupos.VinculosVariante);
    }
}
