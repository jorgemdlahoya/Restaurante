using System.Net;
using System.Text.Json;
using Restaurante.Domain.Menu;
using Restaurante.WebApi.Tests.Infraestructura;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.WebApi.Tests.MenuPublico;

[Collection(ColeccionApi.Nombre)]
public sealed class MenuPublicoEndpointsTests : IDisposable
{
    private static readonly DateTimeOffset Ahora = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly FabricaApi _fabrica = new();
    private readonly RestauranteEntidad _a;
    private readonly Guid _centro;
    private readonly Platillo _tacos;
    private readonly Variante _regular;

    public MenuPublicoEndpointsTests()
    {
        _a = _fabrica.SembrarRestaurante("Resto A", "resto-a");
        _centro = _fabrica.SembrarSucursal(_a.Id, "centro", "Centro", "C").Id;
        _fabrica.SembrarSucursal(_a.Id, "norte", "Norte", "N");
        var categoria = Categoria.Crear(_a.Id, new DatosCategoria("Antojitos", null, 1), Ahora);
        _fabrica.Categorias.Categorias.Add(categoria);
        _tacos = Platillo.Crear(_a.Id, categoria.Id, new DatosPlatillo("Tacos", null, "De la casa", 1, []), Ahora);
        _fabrica.Platillos.Platillos.Add(_tacos);
        _regular = Variante.Crear(_a.Id, _tacos.Id, new DatosVariante("Regular", 50m, null), Ahora);
        _fabrica.Variantes.Variantes.Add(_regular);
    }

    public void Dispose() => _fabrica.Dispose();

    private static async Task<JsonElement> LeerAsync(HttpResponseMessage respuesta, HttpStatusCode esperado = HttpStatusCode.OK)
    {
        Assert.Equal(esperado, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    [Fact(DisplayName = "012/RF-01: GET sin token devuelve categorías y platillos en orden")]
    public async Task Get_sin_token_devuelve_el_menu()
    {
        var cliente = _fabrica.CreateClient();
        Assert.Null(cliente.DefaultRequestHeaders.Authorization);

        var json = await LeerAsync(await cliente.GetAsync("/api/r/resto-a/s/centro/menu"));

        var categoria = json.GetProperty("categorias")[0];
        Assert.Equal("Antojitos", categoria.GetProperty("nombre").GetString());
        var platillo = categoria.GetProperty("platillos")[0];
        Assert.Equal(_tacos.Id, platillo.GetProperty("id").GetGuid());
        Assert.Equal("Tacos", platillo.GetProperty("nombre").GetString());
        Assert.Equal("De la casa", platillo.GetProperty("descripcion").GetString());
        Assert.Equal("simple", platillo.GetProperty("tipo").GetString());
        Assert.Equal(_regular.Id, platillo.GetProperty("varianteId").GetGuid());
        Assert.Equal(50m, platillo.GetProperty("precio").GetDecimal());
        Assert.True(!platillo.TryGetProperty("precioDesde", out var desde) || desde.ValueKind == JsonValueKind.Null);
    }

    [Fact(DisplayName = "012/RF-02: lo agotado en una sucursal no sale en ella y sí en otra")]
    public async Task Lo_agotado_en_una_sucursal_no_sale_en_ella()
    {
        _fabrica.Disponibilidad.Platillos.Add(PlatilloAgotado.Crear(_a.Id, _centro, _tacos.Id, Guid.NewGuid(), Ahora));
        var cliente = _fabrica.CreateClient();

        var centro = await LeerAsync(await cliente.GetAsync("/api/r/resto-a/s/centro/menu"));
        var norte = await LeerAsync(await cliente.GetAsync("/api/r/resto-a/s/norte/menu"));

        Assert.Equal(0, centro.GetProperty("categorias").GetArrayLength());
        Assert.Equal(1, norte.GetProperty("categorias").GetArrayLength());
    }

    [Fact(DisplayName = "012/RF-04: un grupo visible lo vuelve configurable y la respuesta no expone estados")]
    public async Task Un_grupo_visible_vuelve_configurable_y_no_se_expone()
    {
        var grupo = GrupoModificadores.Crear(_a.Id, new DatosGrupoModificadores("Extras", 0, 2), Ahora);
        _fabrica.Grupos.Grupos.Add(grupo);
        _fabrica.Opciones.Opciones.Add(OpcionModificador.Crear(_a.Id, grupo.Id, new DatosOpcionModificador("Queso", 5m, 1), Ahora));
        _fabrica.Grupos.VinculosPlatillo.Add(GrupoPlatillo.Crear(_a.Id, grupo.Id, _tacos.Id, Ahora));
        var cliente = _fabrica.CreateClient();

        var respuesta = await cliente.GetAsync("/api/r/resto-a/s/centro/menu");
        var texto = await respuesta.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(texto);

        var platillo = json.RootElement.GetProperty("categorias")[0].GetProperty("platillos")[0];
        Assert.Equal("configurable", platillo.GetProperty("tipo").GetString());
        Assert.Equal(50m, platillo.GetProperty("precioDesde").GetDecimal());
        foreach (var prohibido in new[] { "agotado", "activo" })
        {
            Assert.DoesNotContain($"\"{prohibido}\"", texto, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact(DisplayName = "013/RF-01: un configurable trae ingredientes, variantes ofrecidas y grupos (JSON exacto)")]
    public async Task Un_configurable_trae_ingredientes_variantes_y_grupos()
    {
        var categoria = _fabrica.Categorias.Categorias[0];
        var pozole = Platillo.Crear(_a.Id, categoria.Id, new DatosPlatillo("Pozole", null, null, 2, ["Maiz", "Cerdo"]), Ahora);
        _fabrica.Platillos.Platillos.Add(pozole);
        var chico = Variante.Crear(_a.Id, pozole.Id, new DatosVariante("Chico", 90m, "SKU-1"), Ahora);
        var grande = Variante.Crear(_a.Id, pozole.Id, new DatosVariante("Grande", 120m, null), Ahora);
        _fabrica.Variantes.Variantes.AddRange([chico, grande]);
        var salsa = GrupoModificadores.Crear(_a.Id, new DatosGrupoModificadores("Salsa", 0, 2), Ahora);
        var extras = GrupoModificadores.Crear(_a.Id, new DatosGrupoModificadores("Extras", 1, 1), Ahora);
        _fabrica.Grupos.Grupos.AddRange([salsa, extras]);
        var verde = OpcionModificador.Crear(_a.Id, salsa.Id, new DatosOpcionModificador("Verde", 0m, 1), Ahora);
        var queso = OpcionModificador.Crear(_a.Id, extras.Id, new DatosOpcionModificador("Queso", 10m, 1), Ahora);
        _fabrica.Opciones.Opciones.AddRange([verde, queso]);
        _fabrica.Grupos.VinculosPlatillo.Add(GrupoPlatillo.Crear(_a.Id, salsa.Id, pozole.Id, Ahora));
        _fabrica.Grupos.VinculosVariante.Add(GrupoVariante.Crear(_a.Id, extras.Id, grande.Id, Ahora));

        var texto = await (await _fabrica.CreateClient().GetAsync("/api/r/resto-a/s/centro/menu")).Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(texto);

        var platillos = json.RootElement.GetProperty("categorias")[0].GetProperty("platillos");
        var simple = platillos[0];
        Assert.Equal("simple", simple.GetProperty("tipo").GetString());
        Assert.True(!simple.TryGetProperty("ingredientes", out var i) || i.ValueKind == JsonValueKind.Null);
        Assert.True(!simple.TryGetProperty("grupos", out var g) || g.ValueKind == JsonValueKind.Null);
        Assert.True(!simple.TryGetProperty("variantes", out var v) || v.ValueKind == JsonValueKind.Null);
        var esperado = JsonSerializer.Serialize(new
        {
            id = pozole.Id,
            nombre = "Pozole",
            descripcion = (string?)null,
            tipo = "configurable",
            varianteId = (Guid?)null,
            precio = (decimal?)null,
            precioDesde = 90m,
            ingredientes = pozole.Ingredientes,
            grupos = new[]
            {
                new
                {
                    id = salsa.Id, nombre = "Salsa", minimo = 0, maximo = 2, esObligatorio = false,
                    opciones = new[] { new { id = verde.Id, nombre = "Verde", precioExtra = 0m } },
                },
            },
            variantes = new object[]
            {
                new { id = chico.Id, nombre = "Chico", precio = 90m, grupos = Array.Empty<object>() },
                new
                {
                    id = grande.Id, nombre = "Grande", precio = 120m,
                    grupos = new[]
                    {
                        new
                        {
                            id = extras.Id, nombre = "Extras", minimo = 1, maximo = 1, esObligatorio = true,
                            opciones = new[] { new { id = queso.Id, nombre = "Queso", precioExtra = 10m } },
                        },
                    },
                },
            },
        });
        Assert.Equal(esperado, platillos[1].GetRawText());
    }

    [Fact(DisplayName = "013/RF-03: la respuesta no expone orden, sku, agotado ni activa")]
    public async Task La_respuesta_no_expone_campos_internos()
    {
        var grupo = GrupoModificadores.Crear(_a.Id, new DatosGrupoModificadores("Extras", 0, 2), Ahora);
        _fabrica.Grupos.Grupos.Add(grupo);
        _fabrica.Opciones.Opciones.Add(OpcionModificador.Crear(_a.Id, grupo.Id, new DatosOpcionModificador("Queso", 5m, 1), Ahora));
        _fabrica.Grupos.VinculosPlatillo.Add(GrupoPlatillo.Crear(_a.Id, grupo.Id, _tacos.Id, Ahora));

        var texto = await (await _fabrica.CreateClient().GetAsync("/api/r/resto-a/s/centro/menu")).Content.ReadAsStringAsync();

        Assert.Contains("\"opciones\"", texto);
        foreach (var prohibido in new[] { "orden", "sku", "agotado", "activa", "activo" })
        {
            Assert.DoesNotContain($"\"{prohibido}\"", texto, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory(DisplayName = "012/RF-05: restaurante o sucursal inexistentes o inactivos dan 404")]
    [InlineData("fantasma", "centro", "Restaurante no disponible")]
    [InlineData("resto-a", "fantasma", "Sucursal no disponible")]
    [InlineData("inactivo", "centro", "Restaurante no disponible")]
    [InlineData("resto-a", "apagada", "Sucursal no disponible")]
    public async Task Rutas_no_disponibles_dan_404(string slug, string sucursal, string titulo)
    {
        _fabrica.SembrarRestaurante("Inactivo", "inactivo", activo: false);
        _fabrica.SembrarSucursal(_a.Id, "apagada", "Apagada", "X").Desactivar();

        var json = await LeerAsync(
            await _fabrica.CreateClient().GetAsync($"/api/r/{slug}/s/{sucursal}/menu"), HttpStatusCode.NotFound);

        Assert.Equal(titulo, json.GetProperty("title").GetString());
    }

    [Fact(DisplayName = "012/RNF-01: una sucursal de otro restaurante da 404")]
    public async Task Sucursal_de_otro_restaurante_da_404()
    {
        var b = _fabrica.SembrarRestaurante("Resto B", "resto-b");
        _fabrica.SembrarSucursal(b.Id, "ajena", "Ajena", "J");

        var json = await LeerAsync(
            await _fabrica.CreateClient().GetAsync("/api/r/resto-a/s/ajena/menu"), HttpStatusCode.NotFound);

        Assert.Equal("Sucursal no disponible", json.GetProperty("title").GetString());
    }
}
