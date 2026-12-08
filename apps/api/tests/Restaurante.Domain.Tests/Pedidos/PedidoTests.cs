using Restaurante.Domain.Pedidos;

namespace Restaurante.Domain.Tests.Pedidos;

public class PedidoTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private static readonly Guid SucursalId = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2026, 12, 8, 14, 0, 0, TimeSpan.FromHours(-6));

    private static LineaValidada Linea(string platillo, string variante, decimal precio, int cantidad, params (string grupo, string opcion, decimal extra)[] opciones)
    {
        var varianteOfrecida = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), platillo, variante, true, precio, Array.Empty<GrupoOfrecido>());
        var ops = opciones.Select(o => new OpcionOfrecida(Guid.NewGuid(), o.grupo, o.opcion, o.extra)).ToList();
        return new LineaValidada(varianteOfrecida, ops, cantidad, precio + ops.Sum(o => o.PrecioExtra));
    }

    private static Pedido Nuevo(IReadOnlyList<LineaValidada> lineas, string nombre = "Ana López", string telefono = "+525512345678") =>
        Pedido.Crear(RestauranteId, SucursalId, 7, new DateOnly(2026, 12, 8), CanalPedido.Web, nombre, telefono, lineas, Guid.NewGuid(), Ahora);

    [Fact(DisplayName = "015/RF-05: el pedido copia nombres y precios de cada línea y suma el total")]
    public void CopiaNombresYPreciosYSumaTotal()
    {
        var lineas = new[]
        {
            Linea("Pizza", "Grande", 200m, 2, ("Extras", "Queso", 10m), ("Masa", "Gruesa", 5m)),
            Linea("Refresco", "Lata", 30m, 1),
        };

        var pedido = Nuevo(lineas);

        Assert.Equal(2 * 215m + 30m, pedido.Total);
        Assert.Equal(2, pedido.Lineas.Count);
        var primera = pedido.Lineas[0];
        Assert.Equal(1, primera.Orden);
        Assert.Equal(lineas[0].Variante.PlatilloId, primera.PlatilloId);
        Assert.Equal(lineas[0].Variante.Id, primera.VarianteId);
        Assert.Equal("Pizza", primera.NombrePlatillo);
        Assert.Equal("Grande", primera.NombreVariante);
        Assert.Equal(215m, primera.PrecioUnitario);
        Assert.Equal(2, primera.Cantidad);
        Assert.Equal(430m, primera.Subtotal);
        Assert.Equal(2, primera.Opciones.Count);
        Assert.Equal("Extras", primera.Opciones[0].NombreGrupo);
        Assert.Equal("Queso", primera.Opciones[0].NombreOpcion);
        Assert.Equal(10m, primera.Opciones[0].PrecioExtra);
        Assert.Equal(lineas[0].Opciones[0].Id, primera.Opciones[0].OpcionId);
        Assert.Equal(2, pedido.Lineas[1].Orden);
        Assert.Equal(30m, pedido.Lineas[1].Subtotal);
        Assert.Empty(pedido.Lineas[1].Opciones);
    }

    [Fact(DisplayName = "015/RF-05: un pedido nuevo está pendiente de confirmación")]
    public void PedidoNuevoPendienteDeConfirmacion()
    {
        var clave = Guid.NewGuid();
        var pedido = Pedido.Crear(RestauranteId, SucursalId, 7, new DateOnly(2026, 12, 8), CanalPedido.Web,
            "Ana López", "+525512345678", new[] { Linea("Taco", "Único", 20m, 3) }, clave, Ahora);

        Assert.Equal(EstadoPedido.PendienteConfirmacion, pedido.Estado);
        Assert.NotEqual(Guid.Empty, pedido.Id);
        Assert.Equal(RestauranteId, pedido.RestauranteId);
        Assert.Equal(SucursalId, pedido.SucursalId);
        Assert.Equal(7, pedido.Numero);
        Assert.Equal(new DateOnly(2026, 12, 8), pedido.FechaLocal);
        Assert.Equal(CanalPedido.Web, pedido.Canal);
        Assert.Equal("Ana López", pedido.NombreCliente);
        Assert.Equal("+525512345678", pedido.TelefonoCliente);
        Assert.Equal(clave, pedido.ClaveIdempotencia);
        Assert.Equal(Ahora, pedido.CreadoEn);
    }

    [Fact(DisplayName = "015/RF-05: un pedido exige al menos una línea")]
    public void ExigeLineas()
    {
        Assert.Throws<ArgumentException>(() => Nuevo(Array.Empty<LineaValidada>()));
    }

    [Theory(DisplayName = "015/RF-05: un pedido exige nombre y teléfono ya normalizados")]
    [InlineData("An", "+525512345678")]
    [InlineData(" Ana López", "+525512345678")]
    [InlineData("Ana López", "5512345678")]
    [InlineData("Ana López", "+5255123456")]
    public void ExigeDatosNormalizados(string nombre, string telefono)
    {
        Assert.Throws<ArgumentException>(() => Nuevo(new[] { Linea("Taco", "Único", 20m, 1) }, nombre, telefono));
    }

    [Fact(DisplayName = "015/RF-09: el consentimiento guarda teléfono, versión, sucursal, canal y fecha")]
    public void ConsentimientoGuardaDatos()
    {
        var pedidoId = Guid.NewGuid();

        var c = Consentimiento.Crear(RestauranteId, SucursalId, pedidoId, "+525512345678", "2026-11-01", CanalPedido.WhatsAppBot, Ahora);

        Assert.NotEqual(Guid.Empty, c.Id);
        Assert.Equal(RestauranteId, c.RestauranteId);
        Assert.Equal(SucursalId, c.SucursalId);
        Assert.Equal(pedidoId, c.PedidoId);
        Assert.Equal("+525512345678", c.Telefono);
        Assert.Equal("2026-11-01", c.VersionAviso);
        Assert.Equal(CanalPedido.WhatsAppBot, c.Canal);
        Assert.Equal(Ahora, c.OtorgadoEn);
    }

    [Theory(DisplayName = "015/RF-09: el consentimiento exige teléfono E.164 y versión del aviso")]
    [InlineData("5512345678", "v1")]
    [InlineData("+525512345678", " ")]
    public void ConsentimientoValida(string telefono, string version)
    {
        Assert.Throws<ArgumentException>(() =>
            Consentimiento.Crear(RestauranteId, SucursalId, Guid.NewGuid(), telefono, version, CanalPedido.Web, Ahora));
    }
}
