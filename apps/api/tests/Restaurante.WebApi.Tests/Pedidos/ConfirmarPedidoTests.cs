using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Sucursales;
using Restaurante.WebApi.Tests.Infraestructura;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.WebApi.Tests.Pedidos;

/// <summary>Confirmación del pedido web con el código (016/HU-02) a través del API.</summary>
[Collection(ColeccionApi.Nombre)]
public sealed class ConfirmarPedidoTests : IDisposable
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero);
    private const string Codigo = "4821";

    private readonly RelojFijo _reloj = new(Ahora);
    private readonly FabricaApi _fabrica;
    private readonly Pedido _pedido;
    private readonly VerificacionPedido _verificacion;

    public ConfirmarPedidoTests()
    {
        _fabrica = new FabricaApi
        {
            AjustarServicios = servicios =>
            {
                servicios.RemoveAll<IReloj>();
                servicios.AddSingleton<IReloj>(_reloj);
            },
        };
        var a = _fabrica.SembrarRestaurante("Resto A", "resto-a");
        var centro = _fabrica.SembrarSucursal(a.Id, "centro", "Centro");
        _fabrica.SembrarSucursal(a.Id, "norte", "Norte");
        var b = _fabrica.SembrarRestaurante("Resto B", "resto-b");
        _fabrica.SembrarSucursal(b.Id, "centro", "Centro B");

        _pedido = NuevoPedido(a, centro);
        _fabrica.Pedidos.Pedidos.Add(_pedido);
        _verificacion = VerificacionPedido.Crear(a.Id, centro.Id, _pedido.Id, Codigo, Ahora, _pedido.LimiteConfirmacion);
        _fabrica.Pedidos.Verificaciones.Add(_verificacion);
    }

    public void Dispose() => _fabrica.Dispose();

    private static Pedido NuevoPedido(RestauranteEntidad restaurante, Sucursal sucursal)
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Agua", "Regular", true, 30m, Array.Empty<GrupoOfrecido>());
        var linea = new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 1, 30m);
        return Pedido.Crear(restaurante.Id, sucursal.Id, 3, new DateOnly(2026, 11, 24), CanalPedido.Web,
            "José Ñúñez", "+525512345678", [linea], Guid.NewGuid(), Ahora);
    }

    private async Task<(HttpResponseMessage Respuesta, JsonElement Json)> ConfirmarAsync(
        object cuerpo, string restaurante = "resto-a", string sucursal = "centro", Guid? id = null)
    {
        var respuesta = await _fabrica.CreateClient().PostAsJsonAsync(
            $"/api/r/{restaurante}/s/{sucursal}/pedidos/{id ?? _pedido.Id}/confirmacion", cuerpo);
        var texto = await respuesta.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(texto);
        return (respuesta, json.RootElement.Clone());
    }

    private static string[] ErroresDe(JsonElement json, string campo) =>
        json.GetProperty("errors").GetProperty(campo).EnumerateArray().Select(e => e.GetString()!).ToArray();

    [Fact(DisplayName = "016/RF-05: el código correcto responde 200 con numero y estado")]
    public async Task Codigo_correcto_responde_200()
    {
        var (respuesta, json) = await ConfirmarAsync(new { codigo = Codigo });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(["estado", "numero"], json.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(3, json.GetProperty("numero").GetInt32());
        Assert.Equal("Confirmada", json.GetProperty("estado").GetString());
        Assert.Equal(EstadoPedido.Confirmada, _pedido.Estado);

        var (repetida, jsonRepetida) = await ConfirmarAsync(new { codigo = Codigo });
        Assert.Equal(HttpStatusCode.OK, repetida.StatusCode);
        Assert.Equal("Confirmada", jsonRepetida.GetProperty("estado").GetString());
    }

    [Theory(DisplayName = "016/RF-06: un código que no es de 4 dígitos responde 400 sin contar intento")]
    [InlineData("12a4")]
    [InlineData("123")]
    [InlineData(null)]
    public async Task Formato_invalido_responde_400(string? codigo)
    {
        var (respuesta, json) = await ConfirmarAsync(new Dictionary<string, object?> { ["codigo"] = codigo });

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        Assert.Equal(["El código debe tener 4 dígitos"], ErroresDe(json, "codigo"));
        Assert.Equal(VerificacionPedido.Intentos, _verificacion.IntentosRestantes);
        Assert.Equal(EstadoPedido.PendienteConfirmacion, _pedido.Estado);
    }

    [Fact(DisplayName = "016/RF-07: 400 con intentosRestantes")]
    public async Task Codigo_incorrecto_responde_400_con_intentos()
    {
        var (respuesta, json) = await ConfirmarAsync(new { codigo = "0000" });

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        Assert.Equal(["Código incorrecto. Te quedan 2 intentos"], ErroresDe(json, "codigo"));
        Assert.Equal(2, json.GetProperty("intentosRestantes").GetInt32());
        Assert.Equal(2, _verificacion.IntentosRestantes);

        await ConfirmarAsync(new { codigo = "0000" });
        var (tercera, jsonTercera) = await ConfirmarAsync(new { codigo = "0000" });
        Assert.Equal(HttpStatusCode.BadRequest, tercera.StatusCode);
        Assert.Equal(["Código incorrecto. Pide un código nuevo"], ErroresDe(jsonTercera, "codigo"));
        Assert.Equal(0, jsonTercera.GetProperty("intentosRestantes").GetInt32());

        var (agotado, jsonAgotado) = await ConfirmarAsync(new { codigo = Codigo });
        Assert.Equal(HttpStatusCode.Conflict, agotado.StatusCode);
        Assert.Equal("Conflicto", jsonAgotado.GetProperty("title").GetString());
        Assert.Equal("Pide un código nuevo", jsonAgotado.GetProperty("detail").GetString());
    }

    [Fact(DisplayName = "016/RF-13: confirmar un pedido vencido responde 409 Tu pedido expiró")]
    public async Task Pedido_vencido_responde_409()
    {
        _reloj.Ahora = Ahora.AddMinutes(16);

        var (respuesta, json) = await ConfirmarAsync(new { codigo = Codigo });

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal("Conflicto", json.GetProperty("title").GetString());
        Assert.Equal("Tu pedido expiró. Vuelve a hacerlo", json.GetProperty("detail").GetString());
        Assert.Equal(EstadoPedido.Expirada, _pedido.Estado);
    }

    [Theory(DisplayName = "016/RF-14: un pedido de otra sucursal o restaurante responde 404")]
    [InlineData("resto-a", "norte")]
    [InlineData("resto-b", "centro")]
    public async Task Pedido_ajeno_responde_404(string restaurante, string sucursal)
    {
        var (respuesta, json) = await ConfirmarAsync(new { codigo = "0000" }, restaurante, sucursal);

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        Assert.Equal("Pedido no encontrado", json.GetProperty("detail").GetString());
        Assert.False(json.TryGetProperty("numero", out _));
        Assert.Equal(VerificacionPedido.Intentos, _verificacion.IntentosRestantes);
        Assert.Equal(EstadoPedido.PendienteConfirmacion, _pedido.Estado);
    }

    [Fact(DisplayName = "016/RF-14: un pedido que no existe responde 404")]
    public async Task Pedido_inexistente_responde_404()
    {
        var (respuesta, json) = await ConfirmarAsync(new { codigo = Codigo }, id: Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        Assert.Equal("Pedido no encontrado", json.GetProperty("detail").GetString());
    }
}
