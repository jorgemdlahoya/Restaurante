using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Tests.Infraestructura;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.WebApi.Tests.Tablero;

/// <summary>Aviso de orden lista por WhatsApp y su marca en el tablero de Caja, por HTTP (020/RF-01, RF-04, RF-06).</summary>
[Collection(ColeccionApi.Nombre)]
public sealed class AvisoListaTableroTests : IDisposable
{
    private static readonly DateTimeOffset Creado = new(2026, 12, 8, 14, 0, 0, TimeSpan.FromHours(-6));
    private const string Telefono = "+525512345678";

    private readonly FabricaApi _fabrica = new();
    private readonly RestauranteEntidad _restaurante;
    private readonly Sucursal _centro;

    public AvisoListaTableroTests()
    {
        _restaurante = _fabrica.SembrarRestaurante("La Esquina", "la-esquina");
        _centro = _fabrica.SembrarSucursal(_restaurante.Id, "centro", "Centro", "C");
    }

    public void Dispose() => _fabrica.Dispose();

    private Pedido Sembrar(EstadoPedido estado)
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Tacos", "Orden", false, 130m, []);
        var pedido = Pedido.Crear(_restaurante.Id, _centro.Id, 12, DateOnly.FromDateTime(Creado.UtcDateTime),
            CanalPedido.Web, "Ana López", Telefono, [new LineaValidada(variante, [], 1, 130m)],
            Guid.NewGuid(), Creado);
        typeof(Pedido).GetProperty(nameof(Pedido.Estado))!.SetValue(pedido, estado);
        _fabrica.Pedidos.Pedidos.Add(pedido);
        return pedido;
    }

    private HttpClient ClienteDe(Rol rol)
    {
        var usuario = Usuario.Crear(
            _restaurante.Id, $"u-{Guid.NewGuid():N}", "sin-hash", rol,
            Usuario.CardinalidadValida(rol, 0) ? [] : [_centro.Id], DateTimeOffset.UtcNow);
        _fabrica.Usuarios.Agregar(usuario);
        var cliente = _fabrica.CreateClient();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", _fabrica.EmitirToken(rol, usuarioId: usuario.Id, restauranteId: _restaurante.Id));
        return cliente;
    }

    private static string RutaLista(Guid id) => $"/api/r/la-esquina/s/centro/tablero/pedidos/{id}/lista";

    private const string RutaCaja = "/api/r/la-esquina/s/centro/tablero/caja";

    private static async Task<JsonElement> LeerAsync(HttpResponseMessage respuesta)
    {
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    private static async Task<bool> AvisoEnCajaAsync(HttpClient caja, Guid id)
    {
        var json = await LeerAsync(await caja.GetAsync(RutaCaja));
        var pedido = json.GetProperty("pedidos").EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == id);
        return pedido.GetProperty("avisoListaFallido").GetBoolean();
    }

    [Fact(DisplayName = "020/RF-06: el tablero de Caja devuelve avisoListaFallido falso por defecto")]
    public async Task Caja_devuelve_aviso_falso_por_defecto()
    {
        var pedido = Sembrar(EstadoPedido.ListaParaEntrega);

        Assert.False(await AvisoEnCajaAsync(ClienteDe(Rol.Cajero), pedido.Id));
    }

    [Fact(DisplayName = "020/RF-06: tras un envío fallido el tablero de Caja devuelve avisoListaFallido verdadero")]
    public async Task Caja_devuelve_aviso_verdadero_tras_envio_fallido()
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);
        _fabrica.WhatsApp.Fallar = true;

        var respuesta = await ClienteDe(Rol.Cocinero).PostAsync(RutaLista(pedido.Id), null);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.True(await AvisoEnCajaAsync(ClienteDe(Rol.Cajero), pedido.Id));
    }

    [Fact(DisplayName = "020/RF-04: POST lista responde 200 con el cuerpo de 017 aunque el envío falle")]
    public async Task Lista_responde_200_con_el_cuerpo_de_017_aunque_falle_el_envio()
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);
        _fabrica.WhatsApp.Fallar = true;

        var respuesta = await ClienteDe(Rol.Cocinero).PostAsync(RutaLista(pedido.Id), null);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var json = await LeerAsync(respuesta);
        Assert.Equal(
            ["estado", "id", "pagado", "pagadoEn"],
            json.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(pedido.Id, json.GetProperty("id").GetGuid());
        Assert.Equal("ListaParaEntrega", json.GetProperty("estado").GetString());
        Assert.False(json.GetProperty("pagado").GetBoolean());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("pagadoEn").ValueKind);
        Assert.Empty(_fabrica.WhatsApp.Mensajes);
    }

    [Fact(DisplayName = "020/RF-01: POST lista envía un mensaje con el texto de orden lista al teléfono del cliente")]
    public async Task Lista_envia_el_texto_de_orden_lista_al_cliente()
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);

        var respuesta = await ClienteDe(Rol.Cocinero).PostAsync(RutaLista(pedido.Id), null);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var mensaje = Assert.Single(_fabrica.WhatsApp.Mensajes);
        Assert.Equal(_centro.WhatsApp, mensaje.NumeroSucursal);
        Assert.Equal(Telefono, mensaje.TelefonoCliente);
        Assert.Equal("¡Hola Ana López! Tu orden #12 está lista. Ya puedes pasar a recogerla.", mensaje.Texto);
        Assert.False(await AvisoEnCajaAsync(ClienteDe(Rol.Cajero), pedido.Id));
    }
}
