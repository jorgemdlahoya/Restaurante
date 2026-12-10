using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Sucursales;
using Restaurante.WebApi.Tests.Infraestructura;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.WebApi.Tests.Pedidos;

/// <summary>Consulta pública del pedido web (016/HU-05) a través del API.</summary>
[Collection(ColeccionApi.Nombre)]
public sealed class ConsultaPedidoTests : IDisposable
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero);
    private const string Telefono = "+525512345678";
    private const string Codigo = "4821";

    private readonly RelojFijo _reloj = new(Ahora);
    private readonly FabricaApi _fabrica;
    private readonly RestauranteEntidad _a;
    private readonly Pedido _pedido;
    private readonly VerificacionPedido _verificacion;

    public ConsultaPedidoTests()
    {
        _fabrica = new FabricaApi
        {
            AjustarServicios = servicios =>
            {
                servicios.RemoveAll<IReloj>();
                servicios.AddSingleton<IReloj>(_reloj);
            },
        };
        _a = _fabrica.SembrarRestaurante("Resto A", "resto-a");
        var centro = _fabrica.SembrarSucursal(_a.Id, "centro", "Centro");
        _fabrica.SembrarSucursal(_a.Id, "norte", "Norte");
        var b = _fabrica.SembrarRestaurante("Resto B", "resto-b");
        _fabrica.SembrarSucursal(b.Id, "centro", "Centro B");

        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Agua", "Regular", true, 30m, Array.Empty<GrupoOfrecido>());
        var linea = new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 2, 30m);
        _pedido = Pedido.Crear(_a.Id, centro.Id, 3, new DateOnly(2026, 11, 24), CanalPedido.Web,
            "José Ñúñez", Telefono, [linea], Guid.NewGuid(), Ahora);
        _fabrica.Pedidos.Pedidos.Add(_pedido);
        _verificacion = VerificacionPedido.Crear(_a.Id, centro.Id, _pedido.Id, Codigo, Ahora, _pedido.LimiteConfirmacion);
        _fabrica.Pedidos.Verificaciones.Add(_verificacion);
    }

    public void Dispose() => _fabrica.Dispose();

    private async Task<(HttpResponseMessage Respuesta, string Texto, JsonElement Json)> ConsultarAsync(
        string restaurante = "resto-a", string sucursal = "centro", Guid? id = null)
    {
        var respuesta = await _fabrica.CreateClient().GetAsync(
            $"/api/r/{restaurante}/s/{sucursal}/pedidos/{id ?? _pedido.Id}");
        var texto = await respuesta.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(texto);
        return (respuesta, texto, json.RootElement.Clone());
    }

    [Fact(DisplayName = "016/RF-15: la consulta devuelve número, estado, total y los 4 últimos dígitos")]
    public async Task Consulta_devuelve_datos_publicos()
    {
        _reloj.Ahora = Ahora.AddMinutes(2);

        var (respuesta, texto, json) = await ConsultarAsync();

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(
            ["estado", "numero", "telefonoTerminacion", "total", "verificacion"],
            json.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(3, json.GetProperty("numero").GetInt32());
        Assert.Equal("PendienteConfirmacion", json.GetProperty("estado").GetString());
        Assert.Equal(60m, json.GetProperty("total").GetDecimal());
        Assert.Equal("5678", json.GetProperty("telefonoTerminacion").GetString());
        var verificacion = json.GetProperty("verificacion");
        Assert.Equal(
            ["intentosRestantes", "reenviosRestantes", "ultimoEnvioFallido", "venceEn"],
            verificacion.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(Ahora.AddMinutes(10), verificacion.GetProperty("venceEn").GetDateTimeOffset());
        Assert.Equal(3, verificacion.GetProperty("intentosRestantes").GetInt32());
        Assert.Equal(3, verificacion.GetProperty("reenviosRestantes").GetInt32());
        Assert.False(verificacion.GetProperty("ultimoEnvioFallido").GetBoolean());

        Assert.DoesNotContain("José", texto);
        Assert.DoesNotContain("Ñúñez", texto);
        Assert.DoesNotContain(Telefono, texto);
        Assert.DoesNotContain("5512345678", texto);
        Assert.DoesNotContain(Codigo, texto);
        Assert.DoesNotContain("hash", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sal", texto.Replace("total", string.Empty), StringComparison.OrdinalIgnoreCase);
    }

    [Fact(DisplayName = "016/RF-15: un pendiente de más de 15 minutos se ve Expirada sin verificación")]
    public async Task Pendiente_vencido_se_ve_expirada()
    {
        _reloj.Ahora = Ahora.AddMinutes(15).AddSeconds(1);

        var (respuesta, _, json) = await ConsultarAsync();

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("Expirada", json.GetProperty("estado").GetString());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("verificacion").ValueKind);
        // Es una lectura: no escribe el estado.
        Assert.Equal(EstadoPedido.PendienteConfirmacion, _pedido.Estado);
    }

    [Fact(DisplayName = "016/RF-14: consultar un pedido ajeno responde 404")]
    public async Task Pedido_ajeno_responde_404()
    {
        foreach (var (restaurante, sucursal, id) in new (string, string, Guid?)[]
                 {
                     ("resto-a", "norte", null),
                     ("resto-b", "centro", null),
                     ("resto-a", "centro", Guid.NewGuid()),
                 })
        {
            var (respuesta, texto, json) = await ConsultarAsync(restaurante, sucursal, id);

            Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
            Assert.Equal("Pedido no encontrado", json.GetProperty("detail").GetString());
            Assert.DoesNotContain("5678", texto);
        }
    }
}
