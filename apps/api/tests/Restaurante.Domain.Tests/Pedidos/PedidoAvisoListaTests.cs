using Restaurante.Domain.Pedidos;

namespace Restaurante.Domain.Tests.Pedidos;

public class PedidoAvisoListaTests
{
    private static readonly DateTimeOffset Creado = new(2026, 12, 11, 14, 0, 0, TimeSpan.FromHours(-6));

    private static Pedido EnEstado(EstadoPedido estado)
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Taco", "Único", true, 20m, Array.Empty<GrupoOfrecido>());
        var linea = new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 1, 20m);
        var pedido = Pedido.Crear(Guid.NewGuid(), Guid.NewGuid(), 1, new DateOnly(2026, 12, 11), CanalPedido.Web,
            "Ana López", "+525512345678", new[] { linea }, Guid.NewGuid(), Creado);
        if (estado != EstadoPedido.PendienteConfirmacion)
        {
            typeof(Pedido).GetProperty(nameof(Pedido.Estado))!.SetValue(pedido, estado);
        }

        return pedido;
    }

    [Fact(DisplayName = "020/RF-05: un pedido nuevo empieza sin aviso de lista fallido")]
    public void PedidoNuevo_EmpiezaSinAvisoFallido()
    {
        Assert.False(EnEstado(EstadoPedido.PendienteConfirmacion).AvisoListaFallido);
    }

    [Fact(DisplayName = "020/RF-05: MarcarAvisoListaFallido marca el pedido y repetirlo no cambia nada")]
    public void MarcarAvisoListaFallido_MarcaYEsIdempotente()
    {
        var pedido = EnEstado(EstadoPedido.ListaParaEntrega);

        pedido.MarcarAvisoListaFallido();
        Assert.True(pedido.AvisoListaFallido);

        pedido.MarcarAvisoListaFallido();
        Assert.True(pedido.AvisoListaFallido);
    }

    [Theory(DisplayName = "020/RF-05: MarcarAvisoListaFallido no lanza en ningún estado")]
    [InlineData(EstadoPedido.PendienteConfirmacion)]
    [InlineData(EstadoPedido.Confirmada)]
    [InlineData(EstadoPedido.EnPreparacion)]
    [InlineData(EstadoPedido.ListaParaEntrega)]
    [InlineData(EstadoPedido.Entregada)]
    [InlineData(EstadoPedido.Expirada)]
    [InlineData(EstadoPedido.Cancelada)]
    public void MarcarAvisoListaFallido_NoLanzaEnNingunEstado(EstadoPedido estado)
    {
        var pedido = EnEstado(estado);

        pedido.MarcarAvisoListaFallido();

        Assert.True(pedido.AvisoListaFallido);
        Assert.Equal(estado, pedido.Estado);
    }
}
