using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Tests.Infraestructura;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.WebApi.Tests.Tablero;

/// <summary>Cancelación de un pedido desde Caja a través del API (018/HU-01, HU-02).</summary>
[Collection(ColeccionApi.Nombre)]
public sealed class CancelacionTableroTests : IDisposable
{
    private static readonly DateTimeOffset Creado = new(2026, 12, 8, 14, 0, 0, TimeSpan.FromHours(-6));
    private const string Telefono = "+525512345678";

    private readonly FabricaApi _fabrica = new();
    private readonly RestauranteEntidad _restaurante;
    private readonly Sucursal _centro;
    private readonly Sucursal _norte;

    public CancelacionTableroTests()
    {
        _restaurante = _fabrica.SembrarRestaurante("La Esquina", "la-esquina");
        _centro = _fabrica.SembrarSucursal(_restaurante.Id, "centro", "Centro", "C");
        _norte = _fabrica.SembrarSucursal(_restaurante.Id, "norte", "Norte", "N");
    }

    public void Dispose() => _fabrica.Dispose();

    private Pedido Sembrar(RestauranteEntidad restaurante, Sucursal sucursal, EstadoPedido estado, bool pagado = false)
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Tacos", "Orden", false, 130m, []);
        var pedido = Pedido.Crear(restaurante.Id, sucursal.Id, 7, DateOnly.FromDateTime(Creado.UtcDateTime),
            CanalPedido.Web, "Ana López", Telefono, [new LineaValidada(variante, [], 1, 130m)],
            Guid.NewGuid(), Creado);
        if (pagado)
        {
            pedido.Confirmar();
            pedido.MarcarPagado(Creado.AddMinutes(5));
        }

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

    private static string Ruta(string sucursal, Guid id) =>
        $"/api/r/la-esquina/s/{sucursal}/tablero/pedidos/{id}/cancelacion";

    private static Task<HttpResponseMessage> CancelarAsync(
        HttpClient cliente, Guid id, object? cuerpo, string sucursal = "centro") =>
        cliente.PostAsJsonAsync(Ruta(sucursal, id), cuerpo);

    private static async Task<JsonElement> LeerAsync(HttpResponseMessage respuesta)
    {
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    private static void AfirmarSinCancelar(Pedido pedido, EstadoPedido estado)
    {
        Assert.Equal(estado, pedido.Estado);
        Assert.Null(pedido.CanceladoEn);
        Assert.Null(pedido.CanceladoPorUsuarioId);
        Assert.Null(pedido.MotivoCancelacion);
    }

    [Theory(DisplayName = "018/RF-04: el cajero cancela un pedido En preparación: 200, columnas guardadas y pagado intacto")]
    [InlineData("IngredienteAgotado", null, true, "Se agotó un ingrediente")]
    [InlineData("PedidoCliente", "se ignora", false, "El cliente lo pidió")]
    [InlineData("Duplicado", null, false, "Pedido duplicado")]
    [InlineData("SucursalNoAtiende", null, true, "La sucursal no puede atenderlo")]
    [InlineData("Otro", "  Se acabó el gas  ", true, "Se acabó el gas")]
    public async Task Cajero_cancela_un_pedido_en_preparacion(string motivo, string? detalle, bool pagado, string guardado)
    {
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.EnPreparacion, pagado);
        var (cliente, cajero) = ClienteDe(Rol.Cajero, _centro);
        var antes = DateTimeOffset.UtcNow;

        var respuesta = await CancelarAsync(cliente, pedido.Id, new { motivo, detalle });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var json = await LeerAsync(respuesta);
        Assert.Equal(
            ["avisoEnviado", "estado", "id", "pagado"],
            json.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(pedido.Id, json.GetProperty("id").GetGuid());
        Assert.Equal("Cancelada", json.GetProperty("estado").GetString());
        Assert.Equal(pagado, json.GetProperty("pagado").GetBoolean());
        Assert.True(json.GetProperty("avisoEnviado").GetBoolean());

        Assert.Equal(EstadoPedido.Cancelada, pedido.Estado);
        Assert.Equal(pagado, pedido.Pagado);
        Assert.Equal(cajero.Id, pedido.CanceladoPorUsuarioId);
        Assert.Equal(guardado, pedido.MotivoCancelacion);
        Assert.NotNull(pedido.CanceladoEn);
        Assert.InRange(pedido.CanceladoEn!.Value, antes, DateTimeOffset.UtcNow);

        var mensaje = Assert.Single(_fabrica.WhatsApp.Mensajes);
        Assert.Equal(_centro.WhatsApp, mensaje.NumeroSucursal);
        Assert.Equal(Telefono, mensaje.TelefonoCliente);
        Assert.Equal($"Tu pedido #7 fue cancelado. Motivo: {guardado}.", mensaje.Texto);
    }

    [Theory(DisplayName = "018/RF-05: cancelar un pedido Lista para entregar responde 400 con el estado visible")]
    [InlineData(EstadoPedido.ListaParaEntrega, "Lista para entregar")]
    [InlineData(EstadoPedido.Entregada, "Entregada")]
    [InlineData(EstadoPedido.Cancelada, "Cancelada")]
    [InlineData(EstadoPedido.Expirada, "Expirada")]
    public async Task Cancelar_un_pedido_no_cancelable_responde_400(EstadoPedido estado, string visible)
    {
        var pedido = Sembrar(_restaurante, _centro, estado);

        var respuesta = await CancelarAsync(
            ClienteDe(Rol.Cajero, _centro).Cliente, pedido.Id, new { motivo = "Duplicado" });

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        var json = await LeerAsync(respuesta);
        Assert.Equal("Solicitud inválida", json.GetProperty("title").GetString());
        Assert.Equal($"El pedido no se puede pasar de {visible} a Cancelada", json.GetProperty("detail").GetString());
        AfirmarSinCancelar(pedido, estado);
        Assert.Empty(_fabrica.WhatsApp.Mensajes);
    }

    public static TheoryData<string, string> CuerposInvalidos => new()
    {
        { """{ "motivo": "Otro", "detalle": null }""", "detalle" },
        { """{ "motivo": "Otro", "detalle": "   " }""", "detalle" },
        { $$"""{ "motivo": "Otro", "detalle": "{{new string('x', 201)}}" }""", "detalle" },
        { """{ "motivo": "Inventado" }""", "motivo" },
        { """{ "motivo": "otro", "detalle": "minúsculas" }""", "motivo" },
        { """{ "motivo": "4", "detalle": "número como texto" }""", "motivo" },
        { """{ "motivo": null }""", "motivo" },
        { """{ "detalle": "sin motivo" }""", "motivo" },
    };

    [Theory(DisplayName = "018/RF-06: Otro sin detalle o un motivo desconocido responde 400 Solicitud inválida")]
    [MemberData(nameof(CuerposInvalidos))]
    public async Task Motivo_invalido_responde_400(string cuerpo, string campo)
    {
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.Confirmada);

        var respuesta = await ClienteDe(Rol.Cajero, _centro).Cliente.PostAsync(
            Ruta("centro", pedido.Id), new StringContent(cuerpo, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        var json = await LeerAsync(respuesta);
        // Lo rechaza el validador (error en el campo), no el enlace del modelo (error en "cuerpo").
        var errores = json.GetProperty("errors");
        Assert.Equal([campo], errores.EnumerateObject().Select(p => p.Name));
        Assert.DoesNotContain(
            errores.GetProperty(campo).EnumerateArray().Select(e => e.GetString()),
            m => m == "El cuerpo de la petición no es válido.");
        AfirmarSinCancelar(pedido, EstadoPedido.Confirmada);
        Assert.Empty(_fabrica.WhatsApp.Mensajes);
    }

    [Fact(DisplayName = "018/RF-06: Otro con exactamente 200 caracteres se acepta")]
    public async Task Otro_con_200_caracteres_se_acepta()
    {
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.Confirmada);
        var texto = new string('x', 200);

        var respuesta = await CancelarAsync(
            ClienteDe(Rol.Cajero, _centro).Cliente, pedido.Id, new { motivo = "Otro", detalle = $" {texto} " });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(texto, pedido.MotivoCancelacion);
    }

    [Fact(DisplayName = "018/RF-07: el cocinero recibe 403 y sin sesión 401")]
    public async Task Cocinero_403_y_sin_sesion_401()
    {
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.EnPreparacion);

        var cocinero = await CancelarAsync(
            ClienteDe(Rol.Cocinero, _centro).Cliente, pedido.Id, new { motivo = "Duplicado" });
        var anonimo = await CancelarAsync(_fabrica.CreateClient(), pedido.Id, new { motivo = "Duplicado" });

        Assert.Equal(HttpStatusCode.Forbidden, cocinero.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
        AfirmarSinCancelar(pedido, EstadoPedido.EnPreparacion);
        Assert.Empty(_fabrica.WhatsApp.Mensajes);
    }

    [Theory(DisplayName = "018/RF-07: administradores de sucursal y general también cancelan")]
    [InlineData(Rol.AdministradorSucursal)]
    [InlineData(Rol.AdministradorGeneral)]
    public async Task Administradores_cancelan(Rol rol)
    {
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.Confirmada);

        var respuesta = await CancelarAsync(ClienteDe(rol, _centro).Cliente, pedido.Id, new { motivo = "Duplicado" });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(EstadoPedido.Cancelada, pedido.Estado);
    }

    [Fact(DisplayName = "018/RF-08: pedido de otra sucursal o sucursal sin acceso responde 404")]
    public async Task Pedido_de_otra_sucursal_o_sin_acceso_responde_404()
    {
        var deNorte = Sembrar(_restaurante, _norte, EstadoPedido.EnPreparacion);
        var deCentro = Sembrar(_restaurante, _centro, EstadoPedido.EnPreparacion);
        var cajeroCentro = ClienteDe(Rol.Cajero, _centro).Cliente;
        var cajeroAmbas = ClienteDe(Rol.Cajero, _centro, _norte).Cliente;

        // Pedido de norte por la ruta de centro, sucursal no asignada e id inexistente.
        var enOtraSucursal = await CancelarAsync(cajeroAmbas, deNorte.Id, new { motivo = "Duplicado" });
        var sinAcceso = await CancelarAsync(cajeroCentro, deNorte.Id, new { motivo = "Duplicado" }, "norte");
        var inexistente = await CancelarAsync(cajeroCentro, Guid.NewGuid(), new { motivo = "Duplicado" });

        Assert.Equal(HttpStatusCode.NotFound, enOtraSucursal.StatusCode);
        Assert.Equal("Pedido no encontrado", (await LeerAsync(enOtraSucursal)).GetProperty("detail").GetString());
        Assert.Equal(HttpStatusCode.NotFound, sinAcceso.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        Assert.Equal("Pedido no encontrado", (await LeerAsync(inexistente)).GetProperty("detail").GetString());
        AfirmarSinCancelar(deNorte, EstadoPedido.EnPreparacion);
        AfirmarSinCancelar(deCentro, EstadoPedido.EnPreparacion);
        Assert.Empty(_fabrica.WhatsApp.Mensajes);
    }
}
