using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Pedidos;
using Restaurante.WebApi.Tests.Infraestructura;

namespace Restaurante.WebApi.Tests.Pedidos;

/// <summary>Cancelación del pedido web por el cliente a través del API, sin sesión (018/HU-05).</summary>
[Collection(ColeccionApi.Nombre)]
public sealed class CancelacionClienteTests : IDisposable
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero);
    private const string Telefono = "+525512345678";

    private readonly RelojFijo _reloj = new(Ahora);
    private readonly FabricaApi _fabrica;
    private readonly Pedido _pedido;

    public CancelacionClienteTests()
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

        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Agua", "Regular", true, 30m, Array.Empty<GrupoOfrecido>());
        var linea = new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 2, 30m);
        _pedido = Pedido.Crear(a.Id, centro.Id, 3, new DateOnly(2026, 11, 24), CanalPedido.Web,
            "José Ñúñez", Telefono, [linea], Guid.NewGuid(), Ahora);
        _fabrica.Pedidos.Pedidos.Add(_pedido);
        _fabrica.Pedidos.Verificaciones.Add(
            VerificacionPedido.Crear(a.Id, centro.Id, _pedido.Id, "4821", Ahora, _pedido.LimiteConfirmacion));
    }

    public void Dispose() => _fabrica.Dispose();

    private async Task<(HttpResponseMessage Respuesta, string Texto, JsonElement Json)> CancelarAsync(
        string sucursal = "centro", Guid? id = null)
    {
        // Sin cuerpo y sin token: el id del pedido es la credencial del enlace privado.
        var respuesta = await _fabrica.CreateClient().PostAsync(
            $"/api/r/resto-a/s/{sucursal}/pedidos/{id ?? _pedido.Id}/cancelacion", null);
        var texto = await respuesta.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(texto);
        return (respuesta, texto, json.RootElement.Clone());
    }

    private void AfirmarSinCancelar(EstadoPedido estado)
    {
        Assert.Equal(estado, _pedido.Estado);
        Assert.Null(_pedido.CanceladoEn);
        Assert.Null(_pedido.MotivoCancelacion);
    }

    [Fact(DisplayName = "018/RF-15: el cliente cancela su pedido pendiente sin sesión: 200 Cancelada")]
    public async Task Cliente_cancela_su_pedido_pendiente()
    {
        _reloj.Ahora = Ahora.AddMinutes(3);

        var (respuesta, texto, json) = await CancelarAsync();

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        // El mismo contrato que GET pedidos/{id}, sin verificación porque ya no está pendiente.
        Assert.Equal(
            ["estado", "numero", "telefonoTerminacion", "total", "verificacion"],
            json.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal("Cancelada", json.GetProperty("estado").GetString());
        Assert.Equal(3, json.GetProperty("numero").GetInt32());
        Assert.Equal(60m, json.GetProperty("total").GetDecimal());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("verificacion").ValueKind);
        Assert.DoesNotContain(Telefono, texto);

        Assert.Equal(EstadoPedido.Cancelada, _pedido.Estado);
        Assert.Equal(Ahora.AddMinutes(3), _pedido.CanceladoEn);
        Assert.Null(_pedido.CanceladoPorUsuarioId);
        Assert.Equal("Cancelado por el cliente", _pedido.MotivoCancelacion);
        Assert.Empty(_fabrica.WhatsApp.Mensajes);

        // La consulta pública lo ve cancelado.
        var consulta = await _fabrica.CreateClient().GetAsync($"/api/r/resto-a/s/centro/pedidos/{_pedido.Id}");
        using var consultado = JsonDocument.Parse(await consulta.Content.ReadAsStringAsync());
        Assert.Equal("Cancelada", consultado.RootElement.GetProperty("estado").GetString());
    }

    [Theory(DisplayName = "018/RF-16: el cliente no puede cancelar un pedido confirmado: 409")]
    [InlineData(EstadoPedido.Confirmada, "Este pedido ya no se puede cancelar")]
    [InlineData(EstadoPedido.EnPreparacion, "Este pedido ya no se puede cancelar")]
    [InlineData(EstadoPedido.Cancelada, "Este pedido ya no se puede cancelar")]
    [InlineData(EstadoPedido.Expirada, "Tu pedido expiró. Vuelve a hacerlo")]
    public async Task Cliente_no_puede_cancelar_un_pedido_no_pendiente(EstadoPedido estado, string mensaje)
    {
        typeof(Pedido).GetProperty(nameof(Pedido.Estado))!.SetValue(_pedido, estado);

        var (respuesta, _, json) = await CancelarAsync();

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal("Conflicto", json.GetProperty("title").GetString());
        Assert.Equal(mensaje, json.GetProperty("detail").GetString());
        AfirmarSinCancelar(estado);
    }

    [Fact(DisplayName = "018/RF-16: un pendiente vencido se marca Expirada y responde 409 Tu pedido expiró")]
    public async Task Pendiente_vencido_responde_expirado()
    {
        _reloj.Ahora = _pedido.LimiteConfirmacion.AddSeconds(1);

        var (respuesta, _, json) = await CancelarAsync();

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal("Tu pedido expiró. Vuelve a hacerlo", json.GetProperty("detail").GetString());
        AfirmarSinCancelar(EstadoPedido.Expirada);
    }

    [Fact(DisplayName = "018/RF-15: cancelar un pedido de otra sucursal o inexistente responde 404")]
    public async Task Pedido_ajeno_responde_404()
    {
        var (otraSucursal, _, json) = await CancelarAsync("norte");
        var (inexistente, _, _) = await CancelarAsync(id: Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, otraSucursal.StatusCode);
        Assert.Equal("Pedido no encontrado", json.GetProperty("detail").GetString());
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        AfirmarSinCancelar(EstadoPedido.PendienteConfirmacion);
    }
}
