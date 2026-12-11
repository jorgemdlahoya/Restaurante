using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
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

namespace Restaurante.WebApi.Tests.Impresion;

/// <summary>Aviso en tiempo real a los teléfonos de impresión por SignalR (021/RF-19, RF-20).</summary>
[Collection(ColeccionApi.Nombre)]
public sealed class ImpresionHubTests : IAsyncDisposable
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 10, 13, 0, 0, TimeSpan.Zero);
    private const string Codigo = "4821";
    private static readonly TimeSpan Espera = TimeSpan.FromSeconds(10);

    private readonly FabricaApi _fabrica;
    private readonly RestauranteEntidad _restaurante;
    private readonly Sucursal _centro;
    private readonly Sucursal _norte;
    private readonly List<HubConnection> _conexiones = [];

    public ImpresionHubTests()
    {
        _fabrica = new FabricaApi
        {
            AjustarServicios = servicios =>
            {
                servicios.RemoveAll<IReloj>();
                servicios.AddSingleton<IReloj>(new RelojFijo(Ahora));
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

    /// <summary>Registra una impresora por el endpoint de administración y devuelve su código de vinculación.</summary>
    private async Task<string> CodigoDeImpresoraAsync(Sucursal sucursal)
    {
        var admin = Usuario.Crear(_restaurante.Id, $"u-{Guid.NewGuid():N}", "sin-hash", Rol.AdministradorGeneral, [],
            DateTimeOffset.UtcNow);
        _fabrica.Usuarios.Agregar(admin);
        var cliente = _fabrica.CreateClient();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", _fabrica.EmitirToken(Rol.AdministradorGeneral, usuarioId: admin.Id, restauranteId: _restaurante.Id));
        var respuesta = await cliente.PostAsync(
            $"/api/r/la-esquina/s/{sucursal.Slug}/impresoras",
            new StringContent("""{ "nombre": "Barra", "ancho": 58, "estaciones": ["Cocina"] }""", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("codigoVinculacion").GetString()!;
    }

    private Pedido SembrarPendiente(Sucursal sucursal, int numero)
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Agua", "Regular", true, 30m, Array.Empty<GrupoOfrecido>());
        var pedido = Pedido.Crear(_restaurante.Id, sucursal.Id, numero, new DateOnly(2026, 12, 10), CanalPedido.Web,
            "José Ñúñez", "+525512345678", [new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 1, 30m)],
            Guid.NewGuid(), Ahora);
        _fabrica.Pedidos.Pedidos.Add(pedido);
        _fabrica.Pedidos.Verificaciones.Add(
            VerificacionPedido.Crear(_restaurante.Id, sucursal.Id, pedido.Id, Codigo, Ahora, pedido.LimiteConfirmacion));
        return pedido;
    }

    private HubConnection Conexion(string sucursal, string? codigo, List<JsonElement> avisos, SemaphoreSlim llegada)
    {
        var servidor = _fabrica.Server;
        var conexion = new HubConnectionBuilder()
            .WithUrl(new Uri(servidor.BaseAddress, $"/api/r/la-esquina/s/{sucursal}/impresion/tiempo-real"), o =>
            {
                o.HttpMessageHandlerFactory = _ => servidor.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                if (codigo is not null)
                {
                    o.Headers["X-Codigo-Dispositivo"] = codigo;
                }
            })
            .Build();
        conexion.On<JsonElement>("NuevoPedidoGuardado", aviso =>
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

    [Fact(DisplayName = "021/RF-19: un teléfono conectado de la sucursal recibe NuevoPedidoGuardado { pedidoId } al confirmar; el de otra sucursal no")]
    public async Task Telefono_de_la_sucursal_recibe_el_aviso_y_el_de_otra_no()
    {
        _fabrica.CreateClient().Dispose(); // arranca el servidor de pruebas
        var codigoCentro = await CodigoDeImpresoraAsync(_centro);
        var codigoNorte = await CodigoDeImpresoraAsync(_norte);
        var deNorte = SembrarPendiente(_norte, 1);
        var deCentro = SembrarPendiente(_centro, 2);
        List<JsonElement> avisosCentro = [];
        List<JsonElement> avisosNorte = [];
        using var llegadaCentro = new SemaphoreSlim(0);
        using var llegadaNorte = new SemaphoreSlim(0);
        await Conexion("centro", codigoCentro, avisosCentro, llegadaCentro).StartAsync();
        await Conexion("norte", codigoNorte, avisosNorte, llegadaNorte).StartAsync();

        Assert.Equal(HttpStatusCode.OK, (await ConfirmarAsync(_centro, deCentro)).StatusCode);

        Assert.True(await llegadaCentro.WaitAsync(Espera), "No llegó NuevoPedidoGuardado");
        var aviso = Assert.Single(avisosCentro);
        // Sólo el id del pedido, sin datos del cliente.
        Assert.Equal(["pedidoId"], aviso.EnumerateObject().Select(p => p.Name));
        Assert.Equal(deCentro.Id, aviso.GetProperty("pedidoId").GetGuid());

        // El aviso de la otra sucursal llega a la suya y no al teléfono del centro.
        Assert.Equal(HttpStatusCode.OK, (await ConfirmarAsync(_norte, deNorte)).StatusCode);
        Assert.True(await llegadaNorte.WaitAsync(Espera), "No llegó el aviso de la sucursal norte");
        Assert.False(await llegadaCentro.WaitAsync(TimeSpan.FromMilliseconds(500)), "Llegó un aviso de otra sucursal");
        Assert.Single(avisosCentro);
        Assert.Equal(deNorte.Id, Assert.Single(avisosNorte).GetProperty("pedidoId").GetGuid());
    }

    [Theory(DisplayName = "021/RF-19: la conexión sin código o con un código inválido se rechaza")]
    [InlineData("sin código")]
    [InlineData("inválido")]
    [InlineData("de otra sucursal")]
    public async Task Conexion_sin_codigo_valido_se_rechaza(string caso)
    {
        _fabrica.CreateClient().Dispose();
        var codigoNorte = await CodigoDeImpresoraAsync(_norte);
        var codigo = caso switch
        {
            "sin código" => null,
            "inválido" => new string('x', 43),
            _ => codigoNorte,
        };
        var conexion = Conexion("centro", codigo, [], new SemaphoreSlim(0));

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => conexion.StartAsync());

        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
    }
}
