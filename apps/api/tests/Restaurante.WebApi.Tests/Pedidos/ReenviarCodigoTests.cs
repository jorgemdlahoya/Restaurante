using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Sucursales;
using Restaurante.WebApi.Tests.Infraestructura;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.WebApi.Tests.Pedidos;

/// <summary>Reenvío del código del pedido web (016/HU-03) a través del API.</summary>
[Collection(ColeccionApi.Nombre)]
public sealed partial class ReenviarCodigoTests : IDisposable
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero);
    private const string Telefono = "+525512345678";
    private const string Codigo = "4821";

    private readonly RelojFijo _reloj = new(Ahora);
    private FabricaApi _fabrica = null!;
    private RestauranteEntidad _a = null!;
    private Sucursal _centro = null!;
    private Pedido _pedido = null!;
    private VerificacionPedido _verificacion = null!;

    public ReenviarCodigoTests() => Preparar(modoPruebas: false);

    public void Dispose() => _fabrica.Dispose();

    private void Preparar(bool modoPruebas)
    {
        _fabrica?.Dispose();
        _fabrica = new FabricaApi(modoPruebas ? FabricaApi.AjustarModoPruebas : null)
        {
            AjustarServicios = servicios =>
            {
                servicios.RemoveAll<IReloj>();
                servicios.AddSingleton<IReloj>(_reloj);
            },
        };
        _a = _fabrica.SembrarRestaurante("Resto A", "resto-a");
        _centro = _fabrica.SembrarSucursal(_a.Id, "centro", "Centro");
        _fabrica.SembrarSucursal(_a.Id, "norte", "Norte");
        var b = _fabrica.SembrarRestaurante("Resto B", "resto-b");
        _fabrica.SembrarSucursal(b.Id, "centro", "Centro B");

        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Agua", "Regular", true, 30m, Array.Empty<GrupoOfrecido>());
        var linea = new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 1, 30m);
        _pedido = Pedido.Crear(_a.Id, _centro.Id, 3, new DateOnly(2026, 11, 24), CanalPedido.Web,
            "José Ñúñez", Telefono, [linea], Guid.NewGuid(), Ahora);
        _fabrica.Pedidos.Pedidos.Add(_pedido);
        _verificacion = VerificacionPedido.Crear(_a.Id, _centro.Id, _pedido.Id, Codigo, Ahora, _pedido.LimiteConfirmacion);
        _fabrica.Pedidos.Verificaciones.Add(_verificacion);
    }

    private async Task<(HttpResponseMessage Respuesta, string Texto, JsonElement Json)> ReenviarAsync(
        string restaurante = "resto-a", string sucursal = "centro", Guid? id = null)
    {
        var respuesta = await _fabrica.CreateClient().PostAsync(
            $"/api/r/{restaurante}/s/{sucursal}/pedidos/{id ?? _pedido.Id}/codigo", content: null);
        var texto = await respuesta.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(texto);
        return (respuesta, texto, json.RootElement.Clone());
    }

    private static string CodigoDelTexto(string texto) => RegexCodigo().Match(texto).Groups[1].Value;

    [GeneratedRegex(@"^(\d{4}) es tu código")]
    private static partial Regex RegexCodigo();

    [Fact(DisplayName = "016/RF-09: reenviar responde 200 con reenviosRestantes, venceEn y codigoEnviado")]
    public async Task Reenviar_responde_200()
    {
        _reloj.Ahora = Ahora.AddMinutes(2);

        var (respuesta, texto, json) = await ReenviarAsync();

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(
            ["codigoEnviado", "reenviosRestantes", "venceEn"],
            json.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(2, json.GetProperty("reenviosRestantes").GetInt32());
        Assert.True(json.GetProperty("codigoEnviado").GetBoolean());
        Assert.Equal(Ahora.AddMinutes(12), json.GetProperty("venceEn").GetDateTimeOffset());
        var codigo = CodigoDelTexto(Assert.Single(_fabrica.WhatsApp.Mensajes).Texto);
        // Foco 4: con el modo de pruebas apagado la respuesta no trae el código.
        Assert.DoesNotContain(codigo, texto);
        Assert.Equal(VerificacionPedido.Intentos, _verificacion.IntentosRestantes);
    }

    [Fact(DisplayName = "016/RF-10: el cuarto reenvío responde 409")]
    public async Task Cuarto_reenvio_responde_409()
    {
        for (var i = 0; i < VerificacionPedido.Reenvios; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await ReenviarAsync()).Respuesta.StatusCode);
        }

        var (respuesta, _, json) = await ReenviarAsync();

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Conflicto", json.GetProperty("title").GetString());
        Assert.Equal("Ya no puedes pedir más códigos para este pedido", json.GetProperty("detail").GetString());
        Assert.Equal(VerificacionPedido.Reenvios, _fabrica.WhatsApp.Mensajes.Count);
    }

    [Fact(DisplayName = "016/RF-10: un reenvío cuyo envío falla no se descuenta")]
    public async Task Envio_fallido_no_se_descuenta()
    {
        _fabrica.WhatsApp.Fallar = true;
        var (fallido, _, jsonFallido) = await ReenviarAsync();

        Assert.Equal(HttpStatusCode.OK, fallido.StatusCode);
        Assert.False(jsonFallido.GetProperty("codigoEnviado").GetBoolean());
        Assert.Equal(3, jsonFallido.GetProperty("reenviosRestantes").GetInt32());

        _fabrica.WhatsApp.Fallar = false;
        var (_, _, json) = await ReenviarAsync();

        Assert.True(json.GetProperty("codigoEnviado").GetBoolean());
        Assert.Equal(2, json.GetProperty("reenviosRestantes").GetInt32());
    }

    [Fact(DisplayName = "016/RF-10: con 1 reenvío restante, un reenvío fallido responde 1")]
    public async Task Con_un_restante_el_fallido_responde_uno()
    {
        await ReenviarAsync();
        await ReenviarAsync();

        _fabrica.WhatsApp.Fallar = true;
        var (_, _, fallido) = await ReenviarAsync();
        Assert.False(fallido.GetProperty("codigoEnviado").GetBoolean());
        Assert.Equal(1, fallido.GetProperty("reenviosRestantes").GetInt32());

        _fabrica.WhatsApp.Fallar = false;
        var (respuesta, _, ultimo) = await ReenviarAsync();
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(0, ultimo.GetProperty("reenviosRestantes").GetInt32());
        Assert.Equal(HttpStatusCode.Conflict, (await ReenviarAsync()).Respuesta.StatusCode);
    }

    [Fact(DisplayName = "016/RF-11: el reenvío respeta el límite por teléfono")]
    public async Task Reenvio_respeta_limite_por_telefono()
    {
        var otraSucursal = _fabrica.Sucursales.Sucursales.Single(s => s.RestauranteId == _a.Id && s.Id != _centro.Id);
        for (var i = 0; i < 5; i++)
        {
            // Cuenta en todo el restaurante, no sólo en la sucursal del pedido.
            _fabrica.Pedidos.Envios.Add(EnvioCodigo.Crear(_a.Id, otraSucursal.Id, Guid.NewGuid(), Telefono, Ahora.AddMinutes(-10), true));
        }

        var (respuesta, _, json) = await ReenviarAsync();

        Assert.Equal((HttpStatusCode)429, respuesta.StatusCode);
        Assert.Equal("Demasiadas solicitudes", json.GetProperty("title").GetString());
        Assert.Equal("Demasiados códigos para este número. Inténtalo más tarde", json.GetProperty("detail").GetString());
        Assert.Empty(_fabrica.WhatsApp.Mensajes);
        Assert.Equal(VerificacionPedido.Reenvios, _verificacion.ReenviosRestantes);
    }

    [Fact(DisplayName = "016/RF-13: reenviar en un pedido expirado responde 409")]
    public async Task Pedido_expirado_responde_409()
    {
        _reloj.Ahora = Ahora.AddMinutes(16);

        var (respuesta, _, json) = await ReenviarAsync();

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal("Conflicto", json.GetProperty("title").GetString());
        Assert.Equal("Tu pedido expiró. Vuelve a hacerlo", json.GetProperty("detail").GetString());
        Assert.Equal(EstadoPedido.Expirada, _pedido.Estado);
        Assert.Empty(_fabrica.WhatsApp.Mensajes);
    }

    [Fact(DisplayName = "016/RF-04: el reenvío trae codigoPrueba sólo con el modo de pruebas")]
    public async Task Codigo_prueba_solo_con_modo_pruebas()
    {
        var (_, _, apagado) = await ReenviarAsync();
        Assert.False(apagado.TryGetProperty("codigoPrueba", out _));

        Preparar(modoPruebas: true);
        var (respuesta, _, encendido) = await ReenviarAsync();

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var codigo = CodigoDelTexto(Assert.Single(_fabrica.WhatsApp.Mensajes).Texto);
        Assert.Equal(codigo, encendido.GetProperty("codigoPrueba").GetString());
    }

    [Theory(DisplayName = "016/RF-14: reenviar un pedido ajeno responde 404")]
    [InlineData("resto-a", "norte")]
    [InlineData("resto-b", "centro")]
    public async Task Pedido_ajeno_responde_404(string restaurante, string sucursal)
    {
        var (respuesta, _, json) = await ReenviarAsync(restaurante, sucursal);

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        Assert.Equal("Pedido no encontrado", json.GetProperty("detail").GetString());
        Assert.False(json.TryGetProperty("reenviosRestantes", out _));
        Assert.Empty(_fabrica.WhatsApp.Mensajes);
        Assert.Equal(VerificacionPedido.Reenvios, _verificacion.ReenviosRestantes);
    }

    [Fact(DisplayName = "016/RF-09: un pedido de la 015 sin verificación recibe su primer código sin descontar")]
    public async Task Pedido_sin_verificacion_recibe_primer_codigo()
    {
        _fabrica.Pedidos.Verificaciones.Clear();

        var (respuesta, _, json) = await ReenviarAsync();

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(VerificacionPedido.Reenvios, json.GetProperty("reenviosRestantes").GetInt32());
        Assert.True(json.GetProperty("codigoEnviado").GetBoolean());
        Assert.Single(_fabrica.Pedidos.Verificaciones);
        Assert.Single(_fabrica.WhatsApp.Mensajes);
    }
}
