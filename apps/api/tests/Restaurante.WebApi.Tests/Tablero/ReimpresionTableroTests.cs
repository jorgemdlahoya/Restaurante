using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Restaurante.Domain.Impresion;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Tests.Infraestructura;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.WebApi.Tests.Tablero;

/// <summary>Reimpresión de un ticket desde el tablero a través del API (030/HU-01, HU-02).</summary>
[Collection(ColeccionApi.Nombre)]
public sealed class ReimpresionTableroTests : IDisposable
{
    private static readonly DateTimeOffset Creado = new(2026, 12, 8, 14, 0, 0, TimeSpan.FromHours(-6));

    private readonly FabricaApi _fabrica = new();
    private readonly RestauranteEntidad _restaurante;
    private readonly Sucursal _centro;
    private readonly Sucursal _norte;

    public ReimpresionTableroTests()
    {
        _restaurante = _fabrica.SembrarRestaurante("La Esquina", "la-esquina");
        _centro = _fabrica.SembrarSucursal(_restaurante.Id, "centro", "Centro", "C");
        _norte = _fabrica.SembrarSucursal(_restaurante.Id, "norte", "Norte", "N");
    }

    public void Dispose() => _fabrica.Dispose();

    private Pedido Sembrar(RestauranteEntidad restaurante, Sucursal sucursal, EstadoPedido estado)
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Tacos", "Orden", false, 130m, []);
        var pedido = Pedido.Crear(restaurante.Id, sucursal.Id, 7, DateOnly.FromDateTime(Creado.UtcDateTime),
            CanalPedido.Web, "Ana López", "+525512345678", [new LineaValidada(variante, [], 1, 130m)],
            Guid.NewGuid(), Creado);
        typeof(Pedido).GetProperty(nameof(Pedido.Estado))!.SetValue(pedido, estado);
        _fabrica.Pedidos.Pedidos.Add(pedido);
        return pedido;
    }

    private (HttpClient Cliente, Usuario Usuario) ClienteDe(Rol rol, params Sucursal[] sucursales)
    {
        var usuario = Usuario.Crear(
            _restaurante.Id, $"u-{Guid.NewGuid():N}", "sin-hash", rol,
            Usuario.CardinalidadValida(rol, 0) ? [] : sucursales.Select(s => s.Id).ToList(), DateTimeOffset.UtcNow);
        _fabrica.Usuarios.Agregar(usuario);
        var cliente = _fabrica.CreateClient();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", _fabrica.EmitirToken(rol, usuarioId: usuario.Id, restauranteId: _restaurante.Id));
        return (cliente, usuario);
    }

    /// <summary>Registra una impresora en la sucursal centro por el API y devuelve su código de vinculación.</summary>
    private async Task<string> ImpresoraAsync(string estaciones = "\"Mostrador\", \"Cocina\"")
    {
        var respuesta = await ClienteDe(Rol.AdministradorGeneral).Cliente.PostAsync(
            "/api/r/la-esquina/s/centro/impresoras",
            Json($$"""{ "nombre": "Barra {{Guid.NewGuid():N}}", "ancho": 58, "estaciones": [{{estaciones}}] }"""));
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await LeerAsync(respuesta)).GetProperty("codigoVinculacion").GetString()!;
    }

    private static StringContent Json(string cuerpo) => new(cuerpo, Encoding.UTF8, "application/json");

    private static string Ruta(Guid id, string sucursal = "centro") =>
        $"/api/r/la-esquina/s/{sucursal}/tablero/pedidos/{id}/reimpresion";

    private static Task<HttpResponseMessage> ReimprimirAsync(
        HttpClient cliente, Guid id, string estacion = "Cocina", string sucursal = "centro") =>
        cliente.PostAsJsonAsync(Ruta(id, sucursal), new { estacion });

    private static async Task<JsonElement> LeerAsync(HttpResponseMessage respuesta)
    {
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    private static async Task AfirmarProblemaAsync(
        HttpResponseMessage respuesta, HttpStatusCode estado, string titulo, string detalle)
    {
        Assert.Equal(estado, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        var json = await LeerAsync(respuesta);
        Assert.Equal(titulo, json.GetProperty("title").GetString());
        Assert.Equal(detalle, json.GetProperty("detail").GetString());
    }

    private async Task<JsonElement> AfirmarReimpresoAsync(
        HttpResponseMessage respuesta, Pedido pedido, Usuario solicitante, EstacionImpresion estacion)
    {
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var json = await LeerAsync(respuesta);
        Assert.Equal(
            ["estacion", "pedidoId", "trabajoId"],
            json.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        var trabajo = Assert.Single(_fabrica.Impresion.Trabajos);
        Assert.Equal(trabajo.Id, json.GetProperty("trabajoId").GetGuid());
        Assert.Equal(pedido.Id, json.GetProperty("pedidoId").GetGuid());
        Assert.Equal(estacion.ToString(), json.GetProperty("estacion").GetString());
        Assert.Equal(pedido.Id, trabajo.PedidoId);
        Assert.Equal(estacion, trabajo.Estacion);
        Assert.True(trabajo.EsReimpresion);
        Assert.Equal(solicitante.Id, trabajo.SolicitadoPorUsuarioId);
        Assert.Equal(EstadoTrabajoImpresion.Pendiente, trabajo.Estado);
        return json;
    }

    [Fact(DisplayName = "030/RF-01: un cajero reimprime Cocina de un pedido EnPreparacion → 200 y el trabajo queda marcado como reimpresión")]
    public async Task Cajero_reimprime_cocina()
    {
        await ImpresoraAsync();
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.EnPreparacion);
        var (cliente, cajero) = ClienteDe(Rol.Cajero, _centro);

        var respuesta = await ReimprimirAsync(cliente, pedido.Id);

        await AfirmarReimpresoAsync(respuesta, pedido, cajero, EstacionImpresion.Cocina);
    }

    [Theory(DisplayName = "030/RF-01: los administradores de sucursal y general reimprimen el ticket de Mostrador")]
    [InlineData(Rol.AdministradorSucursal)]
    [InlineData(Rol.AdministradorGeneral)]
    public async Task Administradores_reimprimen(Rol rol)
    {
        await ImpresoraAsync();
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.ListaParaEntrega);
        var (cliente, usuario) = ClienteDe(rol, _centro);

        var respuesta = await ReimprimirAsync(cliente, pedido.Id, "Mostrador");

        await AfirmarReimpresoAsync(respuesta, pedido, usuario, EstacionImpresion.Mostrador);
    }

    [Fact(DisplayName = "030/RF-15: un cocinero reimprime Cocina → 200")]
    public async Task Cocinero_reimprime_cocina()
    {
        await ImpresoraAsync();
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.Confirmada);
        var (cliente, cocinero) = ClienteDe(Rol.Cocinero, _centro);

        var respuesta = await ReimprimirAsync(cliente, pedido.Id);

        await AfirmarReimpresoAsync(respuesta, pedido, cocinero, EstacionImpresion.Cocina);
    }

    [Fact(DisplayName = "030/RF-16: un cocinero pide Mostrador → 403 y no se crea trabajo")]
    public async Task Cocinero_no_reimprime_mostrador()
    {
        await ImpresoraAsync();
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.EnPreparacion);

        var respuesta = await ReimprimirAsync(ClienteDe(Rol.Cocinero, _centro).Cliente, pedido.Id, "Mostrador");

        await AfirmarProblemaAsync(respuesta, HttpStatusCode.Forbidden, "Acceso denegado",
            "Un cocinero sólo puede reimprimir la comanda de Cocina.");
        Assert.Empty(_fabrica.Impresion.Trabajos);
    }

    [Fact(DisplayName = "030/RF-02: un pedido de otra sucursal, de otro restaurante o inexistente responde 404 y no crea trabajo")]
    public async Task Pedido_ajeno_responde_404()
    {
        await ImpresoraAsync();
        var otro = _fabrica.SembrarRestaurante("Otro", "otro");
        var centroAjeno = _fabrica.SembrarSucursal(otro.Id, "centro", "Centro ajeno", "O");
        var deNorte = Sembrar(_restaurante, _norte, EstadoPedido.EnPreparacion);
        var ajeno = Sembrar(otro, centroAjeno, EstadoPedido.EnPreparacion);
        var cajero = ClienteDe(Rol.Cajero, _centro, _norte).Cliente;

        foreach (var id in new[] { deNorte.Id, ajeno.Id, Guid.NewGuid() })
        {
            await AfirmarProblemaAsync(await ReimprimirAsync(cajero, id), HttpStatusCode.NotFound,
                "No encontrado", "Pedido no encontrado.");
        }

        // Sucursal no asignada y restaurante ajeno al token: la ruta misma no existe para el usuario.
        var sinAcceso = await ReimprimirAsync(
            ClienteDe(Rol.Cajero, _centro).Cliente, deNorte.Id, sucursal: "norte");
        var otroSlug = await cajero.PostAsJsonAsync(
            $"/api/r/otro/s/centro/tablero/pedidos/{ajeno.Id}/reimpresion", new { estacion = "Cocina" });
        Assert.Equal(HttpStatusCode.NotFound, sinAcceso.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otroSlug.StatusCode);
        Assert.Empty(_fabrica.Impresion.Trabajos);
    }

    [Fact(DisplayName = "030/RF-03: un pedido Entregada → 400 «Este pedido ya no se puede reimprimir»")]
    public async Task Pedido_entregado_responde_400()
    {
        await ImpresoraAsync();
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.Entregada);

        var respuesta = await ReimprimirAsync(ClienteDe(Rol.Cajero, _centro).Cliente, pedido.Id);

        await AfirmarProblemaAsync(respuesta, HttpStatusCode.BadRequest, "Solicitud inválida",
            "Este pedido ya no se puede reimprimir");
        Assert.Empty(_fabrica.Impresion.Trabajos);
    }

    [Theory(DisplayName = "030/RF-04: sin estación o con una desconocida → 400 de validación en estacion")]
    [InlineData("{ }")]
    [InlineData("""{ "estacion": null }""")]
    [InlineData("""{ "estacion": "" }""")]
    [InlineData("""{ "estacion": "Barra" }""")]
    [InlineData("""{ "estacion": "cocina" }""")]
    [InlineData("""{ "estacion": "Ninguna" }""")]
    [InlineData("""{ "estacion": "2" }""")]
    [InlineData("""{ "estacion": "Mostrador, Cocina" }""")]
    public async Task Estacion_invalida_responde_400(string cuerpo)
    {
        await ImpresoraAsync();
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.Confirmada);

        var respuesta = await ClienteDe(Rol.Cajero, _centro).Cliente.PostAsync(Ruta(pedido.Id), Json(cuerpo));

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        var errores = (await LeerAsync(respuesta)).GetProperty("errors");
        // Lo rechaza el validador (error en el campo), no el enlace del modelo (error en "cuerpo").
        Assert.Equal(["estacion"], errores.EnumerateObject().Select(p => p.Name));
        Assert.Empty(_fabrica.Impresion.Trabajos);
    }

    [Fact(DisplayName = "030/RF-05: con un trabajo Pendiente del pedido y la estación → 409 sin crear otro")]
    public async Task Trabajo_esperando_responde_409()
    {
        await ImpresoraAsync();
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.Confirmada);
        _fabrica.Impresion.Trabajos.Add(TrabajoImpresion.Crear(pedido, EstacionImpresion.Cocina, Creado));

        var respuesta = await ReimprimirAsync(ClienteDe(Rol.Cajero, _centro).Cliente, pedido.Id);

        await AfirmarProblemaAsync(respuesta, HttpStatusCode.Conflict, "Conflicto",
            "Ya hay un ticket de Cocina esperando impresión");
        Assert.Single(_fabrica.Impresion.Trabajos);
    }

    [Fact(DisplayName = "030/RF-07: sin impresora que atienda Cocina → 409")]
    public async Task Sin_impresora_responde_409()
    {
        await ImpresoraAsync("\"Mostrador\"");
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.Confirmada);

        var respuesta = await ReimprimirAsync(ClienteDe(Rol.Cajero, _centro).Cliente, pedido.Id);

        await AfirmarProblemaAsync(respuesta, HttpStatusCode.Conflict, "Conflicto",
            "No hay una impresora activa para Cocina en esta sucursal");
        Assert.Empty(_fabrica.Impresion.Trabajos);
    }

    [Fact(DisplayName = "030/RF-01: sin token → 401; el administrador de plataforma no entra a la sucursal (404)")]
    public async Task Sin_acceso_no_reimprime()
    {
        await ImpresoraAsync();
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.Confirmada);
        var plataforma = _fabrica.CreateClient();
        plataforma.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", _fabrica.EmitirToken(Rol.AdministradorPlataforma));

        var anonimo = await ReimprimirAsync(_fabrica.CreateClient(), pedido.Id);
        var ajeno = await ReimprimirAsync(plataforma, pedido.Id);

        Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
        // 004/RF-25: sin sucursales asignadas, el middleware la oculta antes de mirar el rol (Art. 12.5).
        Assert.Equal(HttpStatusCode.NotFound, ajeno.StatusCode);
        Assert.Empty(_fabrica.Impresion.Trabajos);
    }

    [Fact(DisplayName = "030/RF-01: el trabajo creado aparece en la cola del teléfono con el formato de siempre")]
    public async Task El_telefono_lista_la_reimpresion()
    {
        var codigo = await ImpresoraAsync();
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.Confirmada);
        var creado = await LeerAsync(await ReimprimirAsync(ClienteDe(Rol.Cajero, _centro).Cliente, pedido.Id));
        var telefono = _fabrica.CreateClient();
        telefono.DefaultRequestHeaders.Add("X-Codigo-Dispositivo", codigo);

        var respuesta = await telefono.GetAsync("/api/r/la-esquina/s/centro/impresion/trabajos");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var trabajo = Assert.Single((await LeerAsync(respuesta)).EnumerateArray());
        Assert.Equal(
            ["estacion", "estado", "id", "intentos", "numeroOrden", "pedidoId"],
            trabajo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(creado.GetProperty("trabajoId").GetGuid(), trabajo.GetProperty("id").GetGuid());
        Assert.Equal(pedido.Id, trabajo.GetProperty("pedidoId").GetGuid());
        Assert.Equal("Cocina", trabajo.GetProperty("estacion").GetString());
        Assert.Equal("Pendiente", trabajo.GetProperty("estado").GetString());
        Assert.Equal(0, trabajo.GetProperty("intentos").GetInt32());
    }
}
