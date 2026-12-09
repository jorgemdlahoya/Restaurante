using Restaurante.Application.Features.Pedidos.ExpirarPedidosPendientes;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Tests.Features.Pedidos;

/// <summary>Expiración en segundo plano de los pedidos web sin confirmar (016/RF-12).</summary>
public class ExpirarPedidosPendientesTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero);

    private readonly AlmacenPedidos _almacen = new();

    private Pedido Sembrar(DateTimeOffset creadoEn, CanalPedido canal = CanalPedido.Web, bool confirmado = false)
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Agua", "Regular", true, 30m, Array.Empty<GrupoOfrecido>());
        var linea = new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 1, 30m);
        var pedido = Pedido.Crear(Guid.NewGuid(), Guid.NewGuid(), 1, DateOnly.FromDateTime(creadoEn.UtcDateTime), canal,
            "José Ñúñez", "+525512345678", [linea], Guid.NewGuid(), creadoEn);
        if (confirmado)
        {
            pedido.Confirmar();
        }

        _almacen.Pedidos.Add(pedido);
        return pedido;
    }

    [Fact(DisplayName = "016/RF-12: el comando expira los pendientes vencidos y no los confirmados")]
    public async Task Expira_pendientes_vencidos_y_no_confirmados()
    {
        var vencido = Sembrar(Ahora - Pedido.PlazoConfirmacion - TimeSpan.FromSeconds(1));
        var otroVencido = Sembrar(Ahora.AddHours(-2));
        var justo = Sembrar(Ahora - Pedido.PlazoConfirmacion);
        var reciente = Sembrar(Ahora.AddMinutes(-14).AddSeconds(-59));
        var confirmado = Sembrar(Ahora.AddMinutes(-20), confirmado: true);
        var bot = Sembrar(Ahora.AddMinutes(-20), CanalPedido.WhatsAppBot);

        var handler = new ExpirarPedidosPendientesHandler(new PedidoRepositoryEnMemoria(_almacen), new RelojFijo(Ahora));
        var expirados = await handler.Handle(new ExpirarPedidosPendientesCommand(), CancellationToken.None);

        Assert.Equal(2, expirados);
        Assert.Equal(EstadoPedido.Expirada, vencido.Estado);
        Assert.Equal(EstadoPedido.Expirada, otroVencido.Estado);
        // Exactamente a los 15 minutos todavía no vence: vencido es estrictamente mayor.
        Assert.Equal(EstadoPedido.PendienteConfirmacion, justo.Estado);
        Assert.Equal(EstadoPedido.PendienteConfirmacion, reciente.Estado);
        Assert.Equal(EstadoPedido.Confirmada, confirmado.Estado);
        Assert.Equal(EstadoPedido.PendienteConfirmacion, bot.Estado);
    }

    [Fact(DisplayName = "016/RF-12: sin pedidos vencidos el comando no expira ninguno")]
    public async Task Sin_vencidos_no_expira_ninguno()
    {
        var reciente = Sembrar(Ahora.AddMinutes(-1));

        var handler = new ExpirarPedidosPendientesHandler(new PedidoRepositoryEnMemoria(_almacen), new RelojFijo(Ahora));

        Assert.Equal(0, await handler.Handle(new ExpirarPedidosPendientesCommand(), CancellationToken.None));
        Assert.Equal(EstadoPedido.PendienteConfirmacion, reciente.Estado);
    }
}
