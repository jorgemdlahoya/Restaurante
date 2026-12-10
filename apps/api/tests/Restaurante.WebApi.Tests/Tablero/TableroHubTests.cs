using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Tests.Infraestructura;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.WebApi.Tests.Tablero;

/// <summary>Avisos en tiempo real del tablero por SignalR (017/RF-18, RF-19, RNF-02, RNF-03).</summary>
[Collection(ColeccionApi.Nombre)]
public sealed class TableroHubTests : IAsyncDisposable
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 8, 14, 0, 0, TimeSpan.Zero);
    private const string Codigo = "4821";
    private static readonly TimeSpan Espera = TimeSpan.FromSeconds(10);

    private readonly FabricaApi _fabrica;
    private readonly RestauranteEntidad _restaurante;
    private readonly Sucursal _centro;
    private readonly Sucursal _norte;
    private readonly List<HubConnection> _conexiones = [];

    public TableroHubTests()
    {
        var reloj = new RelojFijo(Ahora);
        _fabrica = new FabricaApi
        {
            AjustarServicios = servicios =>
            {
                servicios.RemoveAll<IReloj>();
                servicios.AddSingleton<IReloj>(reloj);
            },
        };
        _restaurante = _fabrica.SembrarRestaurante("La Esquina", "la-esquina");
        _centro = _fabrica.SembrarSucursal(_restaurante.Id, "centro", "Centro", "C");
        _norte = _fabrica.SembrarSucursal(_restaurante.Id, "norte", "Norte", "N");
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var conexion in _conexiones)
        {
            await conexion.DisposeAsync();
        }

        _fabrica.Dispose();
    }

    private Pedido SembrarPendiente(Sucursal sucursal, int numero)
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Agua", "Regular", true, 30m, Array.Empty<GrupoOfrecido>());
        var pedido = Pedido.Crear(_restaurante.Id, sucursal.Id, numero, new DateOnly(2026, 12, 8), CanalPedido.Web,
            "José Ñúñez", "+525512345678", [new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 1, 30m)],
            Guid.NewGuid(), Ahora);
        _fabrica.Pedidos.Pedidos.Add(pedido);
        _fabrica.Pedidos.Verificaciones.Add(
            VerificacionPedido.Crear(_restaurante.Id, sucursal.Id, pedido.Id, Codigo, Ahora, pedido.LimiteConfirmacion));
        return pedido;
    }

    private string TokenDe(Rol rol, params Sucursal[] sucursales)
    {
        var usuario = Usuario.Crear(
            rol == Rol.AdministradorPlataforma ? null : _restaurante.Id, $"u-{Guid.NewGuid():N}", "sin-hash", rol,
            Usuario.CardinalidadValida(rol, 0) ? [] : sucursales.Select(s => s.Id).ToList(), DateTimeOffset.UtcNow);
        _fabrica.Usuarios.Agregar(usuario);
        return _fabrica.EmitirToken(
            rol, usuarioId: usuario.Id, restauranteId: rol == Rol.AdministradorPlataforma ? null : _restaurante.Id);
    }

    private static string RutaHub(string sucursal) => $"/api/r/la-esquina/s/{sucursal}/tablero/tiempo-real";

    /// <summary>Conexión por LongPolling contra el TestServer; los avisos recibidos van a <paramref name="avisos"/>.</summary>
    /// <remarks>
    /// Con <paramref name="webSocket"/> usa el WebSocket del TestServer y, como el navegador, manda el token en
    /// <c>?access_token=</c> de la URL del WebSocket (no en cabecera).
    /// </remarks>
    private HubConnection Conexion(
        string sucursal, string? token, List<JsonElement> avisos, SemaphoreSlim llegada, bool webSocket = false)
    {
        var servidor = _fabrica.Server;
        var conexion = new HubConnectionBuilder()
            .WithUrl(new Uri(servidor.BaseAddress, RutaHub(sucursal)), o =>
            {
                o.HttpMessageHandlerFactory = _ => servidor.CreateHandler();
                if (token is not null)
                {
                    o.AccessTokenProvider = () => Task.FromResult<string?>(token);
                }

                if (!webSocket)
                {
                    o.Transports = HttpTransportType.LongPolling;
                    return;
                }

                o.Transports = HttpTransportType.WebSockets;
                o.WebSocketFactory = async (contexto, ct) =>
                {
                    var uri = new UriBuilder(contexto.Uri);
                    uri.Query = $"{uri.Query.TrimStart('?')}&access_token={Uri.EscapeDataString(token ?? string.Empty)}";
                    return await servidor.CreateWebSocketClient().ConnectAsync(uri.Uri, ct);
                };
            })
            .Build();
        conexion.On<JsonElement>("PedidoCambio", aviso =>
        {
            lock (avisos)
            {
                avisos.Add(aviso.Clone());
            }

            llegada.Release();
        });
        _conexiones.Add(conexion);
        return conexion;
    }

    private async Task<HttpResponseMessage> ConfirmarAsync(Sucursal sucursal, Pedido pedido) =>
        await _fabrica.CreateClient().PostAsJsonAsync(
            $"/api/r/la-esquina/s/{sucursal.Slug}/pedidos/{pedido.Id}/confirmacion", new { codigo = Codigo });

    [Fact(DisplayName = "017/RF-18: un cocinero conectado a la sucursal A recibe PedidoCambio nuevo al confirmar un pedido de A")]
    public async Task Cocinero_recibe_aviso_nuevo_de_su_sucursal()
    {
        _fabrica.CreateClient().Dispose(); // arranca el servidor de pruebas
        var pedido = SembrarPendiente(_centro, 1);
        List<JsonElement> avisos = [];
        using var llegada = new SemaphoreSlim(0);
        var conexion = Conexion("centro", TokenDe(Rol.Cocinero, _centro), avisos, llegada);
        await conexion.StartAsync();

        var respuesta = await ConfirmarAsync(_centro, pedido);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.True(await llegada.WaitAsync(Espera), "No llegó PedidoCambio");
        var aviso = Assert.Single(avisos);
        // RNF-03: sólo el id y el tipo, sin datos del cliente.
        Assert.Equal(["pedidoId", "tipo"], aviso.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(pedido.Id, aviso.GetProperty("pedidoId").GetGuid());
        Assert.Equal("nuevo", aviso.GetProperty("tipo").GetString());
    }

    [Fact(DisplayName = "017/RF-18: por WebSocket con access_token en la URL también recibe PedidoCambio nuevo")]
    public async Task Por_websocket_recibe_aviso_nuevo()
    {
        _fabrica.CreateClient().Dispose();
        var pedido = SembrarPendiente(_centro, 1);
        List<JsonElement> avisos = [];
        using var llegada = new SemaphoreSlim(0);
        var conexion = Conexion("centro", TokenDe(Rol.AdministradorSucursal, _centro), avisos, llegada, webSocket: true);
        await conexion.StartAsync();

        Assert.Equal(HttpStatusCode.OK, (await ConfirmarAsync(_centro, pedido)).StatusCode);

        Assert.True(await llegada.WaitAsync(Espera), "No llegó PedidoCambio por WebSocket");
        var aviso = Assert.Single(avisos);
        Assert.Equal(pedido.Id, aviso.GetProperty("pedidoId").GetGuid());
        Assert.Equal("nuevo", aviso.GetProperty("tipo").GetString());
    }

    [Fact(DisplayName = "017/RF-18: no recibe avisos de pedidos de la sucursal B")]
    public async Task No_recibe_avisos_de_otra_sucursal()
    {
        _fabrica.CreateClient().Dispose();
        var deNorte = SembrarPendiente(_norte, 1);
        var deCentro = SembrarPendiente(_centro, 2);
        List<JsonElement> avisos = [];
        using var llegada = new SemaphoreSlim(0);
        var conexion = Conexion("centro", TokenDe(Rol.Cajero, _centro), avisos, llegada);
        await conexion.StartAsync();

        Assert.Equal(HttpStatusCode.OK, (await ConfirmarAsync(_norte, deNorte)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ConfirmarAsync(_centro, deCentro)).StatusCode);

        // El aviso de la sucursal propia llega; el de la B, que se envió antes, nunca.
        Assert.True(await llegada.WaitAsync(Espera), "No llegó el aviso de la sucursal propia");
        Assert.False(await llegada.WaitAsync(TimeSpan.FromMilliseconds(500)), "Llegó un aviso de más");
        var aviso = Assert.Single(avisos);
        Assert.Equal(deCentro.Id, aviso.GetProperty("pedidoId").GetGuid());
    }

    [Fact(DisplayName = "017/RF-19: conectarse a una sucursal no asignada falla con 404")]
    public async Task Sucursal_no_asignada_falla_con_404()
    {
        _fabrica.CreateClient().Dispose();
        var deNorte = SembrarPendiente(_norte, 1);
        List<JsonElement> avisos = [];
        using var llegada = new SemaphoreSlim(0);
        var conexion = Conexion("norte", TokenDe(Rol.Cocinero, _centro), avisos, llegada);

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => conexion.StartAsync());

        Assert.Equal(HttpStatusCode.NotFound, error.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ConfirmarAsync(_norte, deNorte)).StatusCode);
        Assert.False(await llegada.WaitAsync(TimeSpan.FromMilliseconds(300)));
        Assert.Empty(avisos);
    }

    [Fact(DisplayName = "017/RF-19: sin token falla con 401 y con rol de plataforma no se une")]
    public async Task Sin_token_401_y_plataforma_no_se_une()
    {
        _fabrica.CreateClient().Dispose();
        var pedido = SembrarPendiente(_centro, 1);
        List<JsonElement> avisos = [];
        using var llegada = new SemaphoreSlim(0);

        var anonima = Conexion("centro", null, avisos, llegada);
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => anonima.StartAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);

        // Rol de plataforma: rechazada en la negociación o abortada al conectar; en ningún caso recibe avisos.
        var plataforma = Conexion("centro", TokenDe(Rol.AdministradorPlataforma), avisos, llegada);
        try
        {
            await plataforma.StartAsync();
        }
        catch (HttpRequestException)
        {
        }

        Assert.Equal(HttpStatusCode.OK, (await ConfirmarAsync(_centro, pedido)).StatusCode);
        Assert.False(await llegada.WaitAsync(TimeSpan.FromMilliseconds(500)), "La conexión de plataforma recibió un aviso");
        Assert.Empty(avisos);
    }

    [Fact(DisplayName = "017/RNF-02: el token viaja en access_token sólo para la ruta del hub")]
    public async Task Access_token_solo_en_la_ruta_del_hub()
    {
        var token = TokenDe(Rol.Cocinero, _centro);
        var cliente = _fabrica.CreateClient();

        var tablero = await cliente.GetAsync(
            $"/api/r/la-esquina/s/centro/tablero/cocina?access_token={Uri.EscapeDataString(token)}");
        Assert.Equal(HttpStatusCode.Unauthorized, tablero.StatusCode);

        // En la negociación del hub (como hace el navegador con WebSocket) el token de la query sí vale.
        var negociacion = await cliente.PostAsync(
            $"{RutaHub("centro")}/negotiate?negotiateVersion=1&access_token={Uri.EscapeDataString(token)}", null);
        Assert.Equal(HttpStatusCode.OK, negociacion.StatusCode);
    }
}
