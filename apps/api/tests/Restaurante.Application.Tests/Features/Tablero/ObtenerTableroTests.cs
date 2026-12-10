using Restaurante.Application.Features.Tablero.ObtenerTableroCaja;
using Restaurante.Application.Features.Tablero.ObtenerTableroCocina;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Tests.Features.Tablero;

public sealed class ObtenerTableroTests
{
    private static readonly DateTimeOffset Creado = new(2026, 12, 8, 14, 0, 0, TimeSpan.FromHours(-6));

    private readonly AlmacenPedidos _almacen = new();
    private readonly PedidoRepositoryEnMemoria _repo;

    public ObtenerTableroTests()
    {
        _repo = new PedidoRepositoryEnMemoria(_almacen) { ZonaHoraria = "America/Monterrey" };
    }

    private Pedido Sembrar(int numero, EstadoPedido estado, CanalPedido canal = CanalPedido.Web)
    {
        var grupo = new GrupoOfrecido(Guid.NewGuid(), "Salsa", 0, 2, []);
        var verde = new OpcionOfrecida(Guid.NewGuid(), "Salsa", "Verde", 0m);
        var roja = new OpcionOfrecida(Guid.NewGuid(), "Salsa", "Roja", 5m);
        var lineas = new List<LineaValidada>
        {
            new(new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Tacos", "Orden", false, 130m, []), [], 1, 130m),
            new(new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Quesadilla", "Grande", true, 90m, [grupo]), [verde, roja], 2, 95m),
        };
        var pedido = Pedido.Crear(Guid.NewGuid(), Guid.NewGuid(), numero, new DateOnly(2026, 12, 8), canal,
            "Ana López", "+525512345678", lineas, Guid.NewGuid(), Creado.AddMinutes(numero));
        typeof(Pedido).GetProperty(nameof(Pedido.Estado))!.SetValue(pedido, estado);
        _almacen.Pedidos.Add(pedido);
        return pedido;
    }

    [Fact(DisplayName = "017/RF-01: Cocina pide Confirmada y EnPreparacion y mapea líneas y opciones")]
    public async Task Cocina_pide_confirmada_y_en_preparacion_y_mapea_lineas_y_opciones()
    {
        var nuevo = Sembrar(1, EstadoPedido.Confirmada, CanalPedido.WhatsAppBot);
        Sembrar(2, EstadoPedido.EnPreparacion);
        Sembrar(3, EstadoPedido.ListaParaEntrega);
        Sembrar(4, EstadoPedido.Entregada);

        var dto = await new ObtenerTableroCocinaHandler(_repo).Handle(new ObtenerTableroCocinaQuery(), CancellationToken.None);

        Assert.Equal(
            [EstadoPedido.Confirmada, EstadoPedido.EnPreparacion],
            _repo.EstadosSolicitados.OrderBy(e => e));
        Assert.Equal("America/Monterrey", dto.ZonaHoraria);
        Assert.Equal([1, 2], dto.Pedidos.Select(p => p.Numero));
        var primero = dto.Pedidos[0];
        Assert.Equal(nuevo.Id, primero.Id);
        Assert.Equal("WhatsAppBot", primero.Canal);
        Assert.Equal("Confirmada", primero.Estado);
        Assert.Equal(nuevo.CreadoEn, primero.CreadoEn);
        Assert.Equal(2, primero.Lineas.Count);
        Assert.Equal(1, primero.Lineas[0].Cantidad);
        Assert.Equal("Tacos", primero.Lineas[0].NombrePlatillo);
        Assert.Empty(primero.Lineas[0].Opciones);
        var quesadilla = primero.Lineas[1];
        Assert.Equal(2, quesadilla.Cantidad);
        Assert.Equal("Quesadilla", quesadilla.NombrePlatillo);
        Assert.Equal("Grande", quesadilla.NombreVariante);
        Assert.Equal(
            [new OpcionCocinaDto("Salsa", "Verde"), new OpcionCocinaDto("Salsa", "Roja")], quesadilla.Opciones);
    }

    [Fact(DisplayName = "017/RF-10: Caja pide los tres estados activos y mapea cliente, total y pago")]
    public async Task Caja_pide_los_tres_estados_activos_y_mapea_cliente_total_y_pago()
    {
        var pedido = Sembrar(1, EstadoPedido.ListaParaEntrega);
        pedido.MarcarPagado(Creado.AddMinutes(20));
        Sembrar(2, EstadoPedido.Confirmada);
        Sembrar(3, EstadoPedido.Cancelada);

        var dto = await new ObtenerTableroCajaHandler(_repo).Handle(new ObtenerTableroCajaQuery(), CancellationToken.None);

        Assert.Equal(
            [EstadoPedido.Confirmada, EstadoPedido.EnPreparacion, EstadoPedido.ListaParaEntrega],
            _repo.EstadosSolicitados.OrderBy(e => e));
        Assert.Equal("America/Monterrey", dto.ZonaHoraria);
        Assert.Equal([1, 2], dto.Pedidos.Select(p => p.Numero));
        var primero = dto.Pedidos[0];
        Assert.Equal(pedido.Id, primero.Id);
        Assert.Equal("Web", primero.Canal);
        Assert.Equal("ListaParaEntrega", primero.Estado);
        Assert.Equal("Ana López", primero.NombreCliente);
        Assert.Equal("+525512345678", primero.TelefonoCliente);
        Assert.Equal(pedido.Total, primero.Total);
        Assert.True(primero.Pagado);
        Assert.Equal(pedido.PagadoEn, primero.PagadoEn);
        Assert.False(dto.Pedidos[1].Pagado);
        Assert.Null(dto.Pedidos[1].PagadoEn);
    }
}
