using Restaurante.Domain.Pedidos;

namespace Restaurante.Domain.Tests.Pedidos;

public class PedidoTableroTests
{
    private static readonly DateTimeOffset Creado = new(2026, 12, 8, 14, 0, 0, TimeSpan.FromHours(-6));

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

    public static TheoryData<string, EstadoPedido> TransicionesNoPermitidas()
    {
        var datos = new TheoryData<string, EstadoPedido>();
        var permitidos = new Dictionary<string, EstadoPedido[]>
        {
            ["IniciarPreparacion"] = [EstadoPedido.Confirmada, EstadoPedido.EnPreparacion],
            ["MarcarLista"] = [EstadoPedido.EnPreparacion, EstadoPedido.ListaParaEntrega],
            ["Entregar"] = [EstadoPedido.ListaParaEntrega, EstadoPedido.Entregada],
        };
        foreach (var (accion, ok) in permitidos)
        {
            foreach (var estado in Enum.GetValues<EstadoPedido>().Where(e => !ok.Contains(e)))
            {
                datos.Add(accion, estado);
            }
        }

        return datos;
    }

    private static void Ejecutar(Pedido pedido, string accion)
    {
        switch (accion)
        {
            case "IniciarPreparacion": pedido.IniciarPreparacion(); break;
            case "MarcarLista": pedido.MarcarLista(); break;
            default: pedido.Entregar(); break;
        }
    }

    private static string Destino(string accion) => accion switch
    {
        "IniciarPreparacion" => "En preparación",
        "MarcarLista" => "Lista para entregar",
        _ => "Entregada",
    };

    [Fact(DisplayName = "017/RF-06: iniciar preparación pasa de Confirmada a EnPreparacion y repetirlo no cambia nada")]
    public void IniciarPreparacionEsIdempotente()
    {
        var pedido = EnEstado(EstadoPedido.Confirmada);

        pedido.IniciarPreparacion();
        Assert.Equal(EstadoPedido.EnPreparacion, pedido.Estado);

        pedido.IniciarPreparacion();
        Assert.Equal(EstadoPedido.EnPreparacion, pedido.Estado);
    }

    [Fact(DisplayName = "017/RF-07: marcar lista pasa de EnPreparacion a ListaParaEntrega y repetirlo no cambia nada")]
    public void MarcarListaEsIdempotente()
    {
        var pedido = EnEstado(EstadoPedido.EnPreparacion);

        pedido.MarcarLista();
        Assert.Equal(EstadoPedido.ListaParaEntrega, pedido.Estado);

        pedido.MarcarLista();
        Assert.Equal(EstadoPedido.ListaParaEntrega, pedido.Estado);
    }

    [Theory(DisplayName = "017/RF-08: las transiciones no permitidas lanzan con el nombre visible de los estados")]
    [MemberData(nameof(TransicionesNoPermitidas))]
    public void TransicionNoPermitidaLanza(string accion, EstadoPedido estado)
    {
        var pedido = EnEstado(estado);

        var ex = Assert.Throws<TransicionInvalidaException>(() => Ejecutar(pedido, accion));

        Assert.Equal($"El pedido no se puede pasar de {NombresEstado.Visible(estado)} a {Destino(accion)}", ex.Message);
        Assert.Equal(estado, pedido.Estado);
    }

    [Fact(DisplayName = "017/RF-08: las transiciones no permitidas lanzan con el nombre visible de los estados (ejemplo literal)")]
    public void MensajeLiteral()
    {
        var pedido = EnEstado(EstadoPedido.Confirmada);

        var ex = Assert.Throws<TransicionInvalidaException>(pedido.MarcarLista);

        Assert.Equal("El pedido no se puede pasar de Nuevo a Lista para entregar", ex.Message);
    }

    [Theory(DisplayName = "017/RF-13: cobrar fija Pagado y PagadoEn y repetirlo no cambia la fecha")]
    [InlineData(EstadoPedido.Confirmada)]
    [InlineData(EstadoPedido.EnPreparacion)]
    [InlineData(EstadoPedido.ListaParaEntrega)]
    public void CobrarEsIdempotente(EstadoPedido estado)
    {
        var pedido = EnEstado(estado);
        var primera = Creado.AddMinutes(30);

        Assert.False(pedido.Pagado);
        Assert.Null(pedido.PagadoEn);

        pedido.MarcarPagado(primera);
        Assert.True(pedido.Pagado);
        Assert.Equal(primera, pedido.PagadoEn);

        pedido.MarcarPagado(primera.AddMinutes(5));
        Assert.True(pedido.Pagado);
        Assert.Equal(primera, pedido.PagadoEn);
        Assert.Equal(estado, pedido.Estado);
    }

    [Theory(DisplayName = "017/RF-13: cobrar un pedido pendiente, entregado, expirado o cancelado lanza PedidoNoCobrableException")]
    [InlineData(EstadoPedido.PendienteConfirmacion)]
    [InlineData(EstadoPedido.Entregada)]
    [InlineData(EstadoPedido.Expirada)]
    [InlineData(EstadoPedido.Cancelada)]
    public void CobrarNoCobrableLanza(EstadoPedido estado)
    {
        var pedido = EnEstado(estado);

        var ex = Assert.Throws<PedidoNoCobrableException>(() => pedido.MarcarPagado(Creado));

        Assert.Equal("Este pedido ya no se puede cobrar", ex.Message);
        Assert.False(pedido.Pagado);
        Assert.Null(pedido.PagadoEn);
    }

    [Fact(DisplayName = "017/RF-14: entregar un pedido lista y pagado lo deja Entregada y repetirlo no cambia nada")]
    public void EntregarEsIdempotente()
    {
        var pedido = EnEstado(EstadoPedido.ListaParaEntrega);
        pedido.MarcarPagado(Creado);

        pedido.Entregar();
        Assert.Equal(EstadoPedido.Entregada, pedido.Estado);

        pedido.Entregar();
        Assert.Equal(EstadoPedido.Entregada, pedido.Estado);
    }

    [Fact(DisplayName = "017/RF-15: entregar un pedido lista sin pagar lanza PedidoSinPagarException")]
    public void EntregarSinPagarLanza()
    {
        var pedido = EnEstado(EstadoPedido.ListaParaEntrega);

        var ex = Assert.Throws<PedidoSinPagarException>(pedido.Entregar);

        Assert.Equal("Cobra el pedido antes de entregarlo", ex.Message);
        Assert.Equal(EstadoPedido.ListaParaEntrega, pedido.Estado);
    }
}
