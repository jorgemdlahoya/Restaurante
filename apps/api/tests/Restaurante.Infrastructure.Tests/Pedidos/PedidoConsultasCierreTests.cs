using Restaurante.Domain.Pedidos;
using Restaurante.Infrastructure.Persistencia;
using Restaurante.Infrastructure.Tests.Persistencia;

namespace Restaurante.Infrastructure.Tests.Pedidos;

/// <summary>Consultas de pedidos por teléfono del cierre por WhatsApp (025/RF-02, RF-16, RF-19).</summary>
[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class PedidoConsultasCierreTests(PostgresFixture postgres)
{
    private const string Cliente = "+525512345678";
    private static readonly DateTimeOffset Ahora = SemillaVerificacion.Ahora;
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static int _numero = 9000;

    private static Pedido NuevoPedido(
        Guid r, Guid s, DateTimeOffset creadoEn, string nombre = "José Ñúñez", string telefono = Cliente,
        CanalPedido canal = CanalPedido.WhatsAppBot, EstadoPedido estado = EstadoPedido.Confirmada, int? numero = null)
    {
        var linea = new LineaValidada(
            new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Tacos al pastor", "Orden", false, 130m, []), [], 1, 130m);
        var pedido = Pedido.Crear(r, s, numero ?? Interlocked.Increment(ref _numero),
            DateOnly.FromDateTime(creadoEn.UtcDateTime), canal, nombre, telefono, [linea], Guid.NewGuid(), creadoEn);
        switch (estado)
        {
            case EstadoPedido.Confirmada:
                pedido.Confirmar();
                break;
            case EstadoPedido.Expirada:
                pedido.Expirar();
                break;
            case EstadoPedido.Cancelada:
                pedido.CancelarPorCliente(creadoEn);
                break;
        }

        return pedido;
    }

    private static async Task GuardarAsync(string cadena, Guid r, Guid s, Pedido pedido)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var repo = new PedidoRepository(ctx);
        repo.Agregar(pedido);
        await repo.GuardarCambiosAsync(Ct);
    }

    [Fact(DisplayName = "025/RF-02: ObtenerUltimoNombreAsync devuelve el nombre del pedido confirmado más reciente de otra sucursal del mismo restaurante")]
    public async Task Ultimo_nombre_de_otra_sucursal_del_mismo_restaurante()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, sA) = await SemillaVerificacion.SembrarAsync(cadena, "pcc-nombre");
        var sB = await SemillaVerificacion.SembrarSucursalAsync(cadena, r, "sur");
        await GuardarAsync(cadena, r, sA, NuevoPedido(r, sA, Ahora.AddHours(-5), "Nombre Viejo"));
        await GuardarAsync(cadena, r, sB, NuevoPedido(r, sB, Ahora.AddHours(-1), "Nombre Reciente", canal: CanalPedido.Web));

        await using var ctx = PostgresFixture.CrearContexto(cadena, r, sA);
        var nombre = await new PedidoRepository(ctx).ObtenerUltimoNombreAsync(r, Cliente, Ct);

        Assert.Equal("Nombre Reciente", nombre);
    }

    [Fact(DisplayName = "025/RF-02: ignora pedidos pendientes, expirados y cancelados y los de otro restaurante")]
    public async Task Ultimo_nombre_ignora_estados_no_vigentes_y_otros_restaurantes()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "pcc-ign");
        var (otroR, otroS) = await SemillaVerificacion.SembrarAsync(cadena, "pcc-ign-otro");
        await GuardarAsync(cadena, r, s, NuevoPedido(r, s, Ahora.AddHours(-6), "Nombre Válido"));
        await GuardarAsync(cadena, r, s, NuevoPedido(r, s, Ahora.AddHours(-1), "Pendiente Nuevo", estado: EstadoPedido.PendienteConfirmacion));
        await GuardarAsync(cadena, r, s, NuevoPedido(r, s, Ahora.AddHours(-2), "Expirado Nuevo", estado: EstadoPedido.Expirada));
        await GuardarAsync(cadena, r, s, NuevoPedido(r, s, Ahora.AddHours(-3), "Cancelado Nuevo", estado: EstadoPedido.Cancelada));
        await GuardarAsync(cadena, otroR, otroS, NuevoPedido(otroR, otroS, Ahora.AddMinutes(-10), "Otro Restaurante"));

        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var nombre = await new PedidoRepository(ctx).ObtenerUltimoNombreAsync(r, Cliente, Ct);

        Assert.Equal("Nombre Válido", nombre);
    }

    [Fact(DisplayName = "025/RF-02: sin pedidos devuelve null")]
    public async Task Ultimo_nombre_sin_pedidos_devuelve_null()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "pcc-nulo");
        await GuardarAsync(cadena, r, s, NuevoPedido(r, s, Ahora, telefono: "+525500000001"));

        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);

        Assert.Null(await new PedidoRepository(ctx).ObtenerUltimoNombreAsync(r, Cliente, Ct));
    }

    [Fact(DisplayName = "025/RF-16: ContarDeCanalDesdeAsync cuenta los WhatsAppBot de la sucursal posteriores al límite en cualquier estado, y no los Web, los de otra sucursal ni el creado justo en el límite")]
    public async Task Cuenta_los_pedidos_del_canal_posteriores_al_limite()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "pcc-cuenta");
        var otraS = await SemillaVerificacion.SembrarSucursalAsync(cadena, r, "sur");
        var limite = Ahora.AddHours(-1);
        await GuardarAsync(cadena, r, s, NuevoPedido(r, s, limite.AddMinutes(1)));
        await GuardarAsync(cadena, r, s, NuevoPedido(r, s, limite.AddMinutes(2), estado: EstadoPedido.PendienteConfirmacion));
        await GuardarAsync(cadena, r, s, NuevoPedido(r, s, limite.AddMinutes(3), estado: EstadoPedido.Cancelada));
        await GuardarAsync(cadena, r, s, NuevoPedido(r, s, limite));
        await GuardarAsync(cadena, r, s, NuevoPedido(r, s, limite.AddMinutes(4), canal: CanalPedido.Web));
        await GuardarAsync(cadena, r, s, NuevoPedido(r, s, limite.AddMinutes(5), telefono: "+525500000002"));
        await GuardarAsync(cadena, r, otraS, NuevoPedido(r, otraS, limite.AddMinutes(6)));

        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var cuenta = await new PedidoRepository(ctx).ContarDeCanalDesdeAsync(Cliente, CanalPedido.WhatsAppBot, limite, Ct);

        Assert.Equal(3, cuenta);
    }

    [Fact(DisplayName = "025/RF-19: dos transacciones concurrentes, una Web y una WhatsAppBot, en la misma sucursal y día obtienen números distintos y consecutivos")]
    public async Task Dos_transacciones_concurrentes_de_canales_distintos_obtienen_numeros_consecutivos()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "pcc-conc");
        var fecha = DateOnly.FromDateTime(Ahora.UtcDateTime);

        async Task<int> RegistrarAsync(CanalPedido canal)
        {
            await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
            var repo = new PedidoRepository(ctx);
            return await repo.EnTransaccionAsync(async ct =>
            {
                var numero = await repo.SiguienteNumeroAsync(s, fecha, ct);
                repo.Agregar(NuevoPedido(r, s, Ahora, canal: canal, numero: numero));
                await repo.GuardarCambiosAsync(ct);
                return numero;
            }, Ct);
        }

        var numeros = await Task.WhenAll(
            Task.Run(() => RegistrarAsync(CanalPedido.Web)),
            Task.Run(() => RegistrarAsync(CanalPedido.WhatsAppBot)));

        Assert.Equal([1, 2], numeros.OrderBy(n => n));
    }
}
