using Restaurante.Domain.Pedidos;

namespace Restaurante.Domain.Tests.Pedidos;

public class PedidoTransicionesTests
{
    private static readonly DateTimeOffset Creado = new(2026, 12, 8, 14, 0, 0, TimeSpan.FromHours(-6));

    private static Pedido Nuevo()
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Taco", "Único", true, 20m, Array.Empty<GrupoOfrecido>());
        var linea = new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 1, 20m);
        return Pedido.Crear(Guid.NewGuid(), Guid.NewGuid(), 1, new DateOnly(2026, 12, 8), CanalPedido.Web,
            "Ana López", "+525512345678", new[] { linea }, Guid.NewGuid(), Creado);
    }

    private static Pedido EnEstado(EstadoPedido estado)
    {
        var pedido = Nuevo();
        switch (estado)
        {
            case EstadoPedido.PendienteConfirmacion:
                break;
            case EstadoPedido.Expirada:
                pedido.Expirar();
                break;
            case EstadoPedido.Confirmada:
                pedido.Confirmar();
                break;
            default:
                typeof(Pedido).GetProperty(nameof(Pedido.Estado))!.SetValue(pedido, estado);
                break;
        }

        return pedido;
    }

    [Fact(DisplayName = "016/RF-05: confirmar un pedido pendiente lo deja Confirmada y repetirlo no cambia nada")]
    public void ConfirmarEsIdempotente()
    {
        var pedido = Nuevo();

        pedido.Confirmar();
        Assert.Equal(EstadoPedido.Confirmada, pedido.Estado);

        pedido.Confirmar();
        Assert.Equal(EstadoPedido.Confirmada, pedido.Estado);
    }

    [Theory(DisplayName = "016/RF-05: confirmar desde un estado distinto de pendiente o confirmada es inválido")]
    [InlineData(EstadoPedido.Expirada)]
    [InlineData(EstadoPedido.Cancelada)]
    [InlineData(EstadoPedido.EnPreparacion)]
    public void ConfirmarDesdeOtroEstadoFalla(EstadoPedido estado)
    {
        var pedido = EnEstado(estado);

        Assert.Throws<TransicionInvalidaException>(pedido.Confirmar);
        Assert.Equal(estado, pedido.Estado);
    }

    [Theory(DisplayName = "016/RF-12: expirar sólo desde PendienteConfirmacion")]
    [InlineData(EstadoPedido.PendienteConfirmacion, true)]
    [InlineData(EstadoPedido.Confirmada, false)]
    [InlineData(EstadoPedido.EnPreparacion, false)]
    [InlineData(EstadoPedido.ListaParaEntrega, false)]
    [InlineData(EstadoPedido.Entregada, false)]
    [InlineData(EstadoPedido.Expirada, false)]
    [InlineData(EstadoPedido.Cancelada, false)]
    public void ExpirarSoloDesdePendiente(EstadoPedido estado, bool permitido)
    {
        var pedido = EnEstado(estado);

        if (permitido)
        {
            pedido.Expirar();
            Assert.Equal(EstadoPedido.Expirada, pedido.Estado);
        }
        else
        {
            var ex = Assert.Throws<TransicionInvalidaException>(pedido.Expirar);
            Assert.Contains(NombresEstado.Visible(estado), ex.Message);
            Assert.Equal(estado, pedido.Estado);
        }
    }

    [Fact(DisplayName = "016/RF-13: el pedido vence estrictamente después de 15 minutos")]
    public void VenceEstrictamenteDespuesDeQuinceMinutos()
    {
        var pedido = Nuevo();

        Assert.Equal(TimeSpan.FromMinutes(15), Pedido.PlazoConfirmacion);
        Assert.Equal(Creado.AddMinutes(15), pedido.LimiteConfirmacion);
        Assert.False(pedido.VencioConfirmacion(Creado.AddMinutes(15)));
        Assert.True(pedido.VencioConfirmacion(Creado.AddMinutes(15).AddMilliseconds(1)));
    }

    [Fact(DisplayName = "016/RF-13: el estado efectivo de un pendiente vencido es Expirada")]
    public void EstadoEfectivoDePendienteVencidoEsExpirada()
    {
        var pedido = Nuevo();

        Assert.Equal(EstadoPedido.PendienteConfirmacion, pedido.EstadoEfectivo(Creado.AddMinutes(15)));
        Assert.Equal(EstadoPedido.Expirada, pedido.EstadoEfectivo(Creado.AddMinutes(15).AddMilliseconds(1)));
        Assert.Equal(EstadoPedido.PendienteConfirmacion, pedido.Estado);

        pedido.Confirmar();
        Assert.Equal(EstadoPedido.Confirmada, pedido.EstadoEfectivo(Creado.AddHours(2)));
    }
}
