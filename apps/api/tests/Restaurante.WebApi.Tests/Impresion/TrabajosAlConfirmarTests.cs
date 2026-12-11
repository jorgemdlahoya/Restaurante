using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Impresion;
using Restaurante.Domain.Pedidos;
using Restaurante.WebApi.Tests.Infraestructura;

namespace Restaurante.WebApi.Tests.Impresion;

/// <summary>Trabajos de impresión al confirmar el pedido web (021/RF-10, RF-11).</summary>
[Collection(ColeccionApi.Nombre)]
public sealed class TrabajosAlConfirmarTests : IDisposable
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero);
    private const string Codigo = "4821";

    private readonly FabricaApi _fabrica;
    private readonly Pedido _pedido;
    private readonly Guid _restauranteId;
    private readonly Guid _sucursalId;

    public TrabajosAlConfirmarTests()
    {
        _fabrica = new FabricaApi
        {
            AjustarServicios = servicios =>
            {
                servicios.RemoveAll<IReloj>();
                servicios.AddSingleton<IReloj>(new RelojFijo(Ahora));
            },
        };
        var a = _fabrica.SembrarRestaurante("Resto A", "resto-a");
        var centro = _fabrica.SembrarSucursal(a.Id, "centro", "Centro");
        _restauranteId = a.Id;
        _sucursalId = centro.Id;
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Agua", "Regular", true, 30m, Array.Empty<GrupoOfrecido>());
        _pedido = Pedido.Crear(a.Id, centro.Id, 3, new DateOnly(2026, 11, 24), CanalPedido.Web,
            "José Ñúñez", "+525512345678", [new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 1, 30m)],
            Guid.NewGuid(), Ahora);
        _fabrica.Pedidos.Pedidos.Add(_pedido);
        _fabrica.Pedidos.Verificaciones.Add(
            VerificacionPedido.Crear(a.Id, centro.Id, _pedido.Id, Codigo, Ahora, _pedido.LimiteConfirmacion));
    }

    public void Dispose() => _fabrica.Dispose();

    private async Task<JsonElement> ConfirmarAsync()
    {
        var respuesta = await _fabrica.CreateClient().PostAsJsonAsync(
            $"/api/r/resto-a/s/centro/pedidos/{_pedido.Id}/confirmacion", new { codigo = Codigo });
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    [Fact(DisplayName = "021/RF-10: confirmar el pedido web con el código crea los trabajos y responde como en 016")]
    public async Task Confirmar_crea_trabajos()
    {
        _fabrica.Impresion.Dispositivos.Add(DispositivoImpresion.Crear(
            _restauranteId, _sucursalId, "Barra", AnchoPapel.Mm80,
            EstacionImpresion.Mostrador | EstacionImpresion.Cocina, new string('a', 64), Ahora));

        var json = await ConfirmarAsync();

        Assert.Equal(["estado", "numero"], json.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(3, json.GetProperty("numero").GetInt32());
        Assert.Equal("Confirmada", json.GetProperty("estado").GetString());
        Assert.Equal([EstacionImpresion.Mostrador, EstacionImpresion.Cocina],
            _fabrica.Impresion.Trabajos.Select(t => t.Estacion));
        Assert.All(_fabrica.Impresion.Trabajos, t =>
        {
            Assert.Equal(_pedido.Id, t.PedidoId);
            Assert.Equal(3, t.NumeroOrden);
            Assert.Equal(EstadoTrabajoImpresion.Pendiente, t.Estado);
        });
    }

    [Fact(DisplayName = "021/RF-11: sin impresoras la confirmación responde igual y no hay trabajos")]
    public async Task Sin_impresoras_no_hay_trabajos()
    {
        var json = await ConfirmarAsync();

        Assert.Equal(3, json.GetProperty("numero").GetInt32());
        Assert.Equal("Confirmada", json.GetProperty("estado").GetString());
        Assert.Empty(_fabrica.Impresion.Trabajos);
    }
}
