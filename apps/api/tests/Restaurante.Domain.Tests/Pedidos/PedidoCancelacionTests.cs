using Restaurante.Domain.Pedidos;

namespace Restaurante.Domain.Tests.Pedidos;

public class PedidoCancelacionTests
{
    private static readonly DateTimeOffset Creado = new(2026, 12, 8, 14, 0, 0, TimeSpan.FromHours(-6));
    private static readonly DateTimeOffset Ahora = Creado.AddMinutes(5);

    private static Pedido EnEstado(EstadoPedido estado)
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Taco", "Único", true, 20m, Array.Empty<GrupoOfrecido>());
        var linea = new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 1, 20m);
        var pedido = Pedido.Crear(Guid.NewGuid(), Guid.NewGuid(), 1, new DateOnly(2026, 12, 8), CanalPedido.Web,
            "Ana López", "+525512345678", new[] { linea }, Guid.NewGuid(), Creado);
        if (estado != EstadoPedido.PendienteConfirmacion)
        {
            typeof(Pedido).GetProperty(nameof(Pedido.Estado))!.SetValue(pedido, estado);
        }

        return pedido;
    }

    [Theory(DisplayName = "018/RF-04: cancelar en caja desde Nuevo o En preparación deja Cancelada con fecha, usuario y motivo")]
    [InlineData(EstadoPedido.Confirmada)]
    [InlineData(EstadoPedido.EnPreparacion)]
    public void CancelarEnCaja_DesdeEstadoCancelable_DejaCancelada(EstadoPedido desde)
    {
        var pedido = EnEstado(desde);
        var usuario = Guid.NewGuid();

        pedido.CancelarEnCaja("Se agotó un ingrediente", usuario, Ahora);

        Assert.Equal(EstadoPedido.Cancelada, pedido.Estado);
        Assert.Equal(Ahora, pedido.CanceladoEn);
        Assert.Equal(usuario, pedido.CanceladoPorUsuarioId);
        Assert.Equal("Se agotó un ingrediente", pedido.MotivoCancelacion);
    }

    [Fact(DisplayName = "018/RF-04: cancelar en caja un pedido pagado conserva Pagado y PagadoEn")]
    public void CancelarEnCaja_Pagado_ConservaPago()
    {
        var pedido = EnEstado(EstadoPedido.EnPreparacion);
        var pagadoEn = Ahora.AddMinutes(-1);
        pedido.MarcarPagado(pagadoEn);

        pedido.CancelarEnCaja("Pedido duplicado", Guid.NewGuid(), Ahora);

        Assert.Equal(EstadoPedido.Cancelada, pedido.Estado);
        Assert.True(pedido.Pagado);
        Assert.Equal(pagadoEn, pedido.PagadoEn);
    }

    [Theory(DisplayName = "018/RF-05: cancelar en caja desde un estado no cancelable lanza y no cambia nada")]
    [InlineData(EstadoPedido.ListaParaEntrega, "Lista para entregar")]
    [InlineData(EstadoPedido.Entregada, null)]
    [InlineData(EstadoPedido.Cancelada, null)]
    [InlineData(EstadoPedido.Expirada, null)]
    [InlineData(EstadoPedido.PendienteConfirmacion, null)]
    public void CancelarEnCaja_EstadoNoCancelable_LanzaSinCambios(EstadoPedido desde, string? visible)
    {
        var pedido = EnEstado(desde);

        var ex = Assert.Throws<TransicionInvalidaException>(
            () => pedido.CancelarEnCaja("Otro", Guid.NewGuid(), Ahora));

        Assert.Equal(desde, ex.Desde);
        Assert.Equal(EstadoPedido.Cancelada, ex.Hacia);
        if (visible is not null)
        {
            Assert.Equal($"El pedido no se puede pasar de {visible} a Cancelada", ex.Message);
        }

        Assert.Equal(desde, pedido.Estado);
        Assert.Null(pedido.CanceladoEn);
        Assert.Null(pedido.CanceladoPorUsuarioId);
        Assert.Null(pedido.MotivoCancelacion);
    }

    [Theory(DisplayName = "018/RF-04: cancelar en caja con motivo vacío o de más de 200 caracteres lanza ArgumentException")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("TOO_LONG")]
    public void CancelarEnCaja_MotivoInvalido_Lanza(string? motivo)
    {
        var pedido = EnEstado(EstadoPedido.Confirmada);
        if (motivo == "TOO_LONG")
        {
            motivo = new string('a', 201);
        }

        Assert.ThrowsAny<ArgumentException>(() => pedido.CancelarEnCaja(motivo!, Guid.NewGuid(), Ahora));

        Assert.Equal(EstadoPedido.Confirmada, pedido.Estado);
        Assert.Null(pedido.MotivoCancelacion);
    }

    [Fact(DisplayName = "018/RF-15: el cliente cancela su pedido pendiente vigente: Cancelada, sin usuario y Cancelado por el cliente")]
    public void CancelarPorCliente_PendienteVigente_DejaCancelada()
    {
        var pedido = EnEstado(EstadoPedido.PendienteConfirmacion);

        pedido.CancelarPorCliente(Ahora);

        Assert.Equal(EstadoPedido.Cancelada, pedido.Estado);
        Assert.Equal(Ahora, pedido.CanceladoEn);
        Assert.Null(pedido.CanceladoPorUsuarioId);
        Assert.Equal("Cancelado por el cliente", pedido.MotivoCancelacion);
        Assert.Equal(Pedido.MotivoCanceladoPorCliente, pedido.MotivoCancelacion);
    }

    [Fact(DisplayName = "018/RF-16: el cliente no puede cancelar un pedido confirmado ni uno pendiente vencido")]
    public void CancelarPorCliente_ConfirmadoOVencido_Lanza()
    {
        var confirmado = EnEstado(EstadoPedido.Confirmada);
        Assert.Throws<TransicionInvalidaException>(() => confirmado.CancelarPorCliente(Ahora));
        Assert.Equal(EstadoPedido.Confirmada, confirmado.Estado);
        Assert.Null(confirmado.MotivoCancelacion);

        var vencido = EnEstado(EstadoPedido.PendienteConfirmacion);
        var tarde = vencido.LimiteConfirmacion.AddSeconds(1);
        Assert.Throws<TransicionInvalidaException>(() => vencido.CancelarPorCliente(tarde));
        Assert.Equal(EstadoPedido.PendienteConfirmacion, vencido.Estado);
        Assert.Null(vencido.CanceladoEn);
    }

    [Fact(DisplayName = "018/RF-18: confirmar un pedido cancelado lanza y no cambia nada")]
    public void Confirmar_Cancelado_Lanza()
    {
        var pedido = EnEstado(EstadoPedido.PendienteConfirmacion);
        pedido.CancelarPorCliente(Ahora);

        Assert.Throws<TransicionInvalidaException>(() => pedido.Confirmar());

        Assert.Equal(EstadoPedido.Cancelada, pedido.Estado);
        Assert.Equal(Pedido.MotivoCanceladoPorCliente, pedido.MotivoCancelacion);
    }
}
