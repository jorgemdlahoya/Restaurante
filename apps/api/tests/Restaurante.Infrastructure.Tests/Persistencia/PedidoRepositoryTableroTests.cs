using Microsoft.EntityFrameworkCore;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Pedidos;
using Restaurante.Infrastructure.Persistencia;

namespace Restaurante.Infrastructure.Tests.Persistencia;

/// <summary>Persistencia del pago y lista de pedidos activos para el tablero de Caja y Cocina (017/RF-01, RF-10, RNF-05).</summary>
[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class PedidoRepositoryTableroTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Ahora = SemillaVerificacion.Ahora;

    private static int _numero;

    private static readonly EstadoPedido[] Activos = [EstadoPedido.Confirmada, EstadoPedido.EnPreparacion, EstadoPedido.ListaParaEntrega];

    /// <summary>Siembra un pedido con dos líneas (la segunda con dos opciones) y lo lleva al estado pedido.</summary>
    private static async Task<Guid> SembrarAsync(
        string cadena, Guid restauranteId, Guid sucursalId, DateTimeOffset creadoEn, EstadoPedido estado)
    {
        var grupo = new GrupoOfrecido(Guid.NewGuid(), "Salsa", 0, 2, []);
        var opcion1 = new OpcionOfrecida(Guid.NewGuid(), grupo.Nombre, "Verde", 0m);
        var opcion2 = new OpcionOfrecida(Guid.NewGuid(), grupo.Nombre, "Roja", 5m);
        var lineas = new List<LineaValidada>
        {
            new(new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Tacos al pastor", "Orden", false, 130m, []), [], 1, 130m),
            new(new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Quesadilla", "Grande", true, 90m, [grupo]),
                [opcion1, opcion2], 2, 95m),
        };
        var pedido = Pedido.Crear(restauranteId, sucursalId, Interlocked.Increment(ref _numero),
            DateOnly.FromDateTime(creadoEn.UtcDateTime), CanalPedido.Web, "José Ñúñez", SemillaVerificacion.Telefono,
            lineas, Guid.NewGuid(), creadoEn);
        if (estado != EstadoPedido.PendienteConfirmacion)
        {
            pedido.Confirmar();
        }

        if (estado is EstadoPedido.EnPreparacion or EstadoPedido.ListaParaEntrega or EstadoPedido.Entregada)
        {
            pedido.IniciarPreparacion();
        }

        if (estado is EstadoPedido.ListaParaEntrega or EstadoPedido.Entregada)
        {
            pedido.MarcarLista();
        }

        if (estado == EstadoPedido.Entregada)
        {
            pedido.MarcarPagado(creadoEn.AddMinutes(30));
            pedido.Entregar();
        }

        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId);
        var repo = new PedidoRepository(ctx);
        repo.Agregar(pedido);
        await repo.GuardarCambiosAsync(CancellationToken.None);
        return pedido.Id;
    }

    [Fact(DisplayName = "017/RF-01: lista los pedidos activos de la sucursal con líneas y opciones en orden")]
    public async Task Lista_activos_de_la_sucursal_con_lineas_y_opciones_en_orden()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "tab-rf01");
        var otraSucursal = await SemillaVerificacion.SembrarSucursalAsync(cadena, r, "norte");
        var (otroRestaurante, sOtro) = await SemillaVerificacion.SembrarAsync(cadena, "tab-rf01-otro");

        var ayer = await SembrarAsync(cadena, r, s, Ahora.AddDays(-1), EstadoPedido.Confirmada);
        var preparacion = await SembrarAsync(cadena, r, s, Ahora.AddMinutes(-20), EstadoPedido.EnPreparacion);
        var lista = await SembrarAsync(cadena, r, s, Ahora.AddMinutes(-10), EstadoPedido.ListaParaEntrega);
        var nuevo = await SembrarAsync(cadena, r, s, Ahora.AddMinutes(-5), EstadoPedido.Confirmada);
        await SembrarAsync(cadena, r, s, Ahora.AddMinutes(-4), EstadoPedido.PendienteConfirmacion);
        await SembrarAsync(cadena, r, s, Ahora.AddMinutes(-3), EstadoPedido.Entregada);
        await SembrarAsync(cadena, r, otraSucursal, Ahora.AddMinutes(-2), EstadoPedido.Confirmada);
        await SembrarAsync(cadena, otroRestaurante, sOtro, Ahora.AddMinutes(-1), EstadoPedido.Confirmada);

        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var repo = new PedidoRepository(ctx);
        var pedidos = await repo.ListarActivosAsync(Activos, CancellationToken.None);

        Assert.Equal([ayer, preparacion, lista, nuevo], pedidos.Select(p => p.Id));
        Assert.All(pedidos, p => Assert.Equal(s, p.SucursalId));
        Assert.All(pedidos, p => Assert.Equal(2, p.Lineas.Count));
        var quesadilla = pedidos[0].Lineas.Single(l => l.NombrePlatillo == "Quesadilla");
        Assert.Equal(["Verde", "Roja"], quesadilla.Opciones.Select(o => o.NombreOpcion));
        Assert.Equal(["Tacos al pastor", "Quesadilla"], pedidos[0].Lineas.OrderBy(l => l.Orden).Select(l => l.NombrePlatillo));
        // Sin seguimiento: el contexto no retiene los pedidos.
        Assert.Empty(ctx.ChangeTracker.Entries());
        Assert.Equal("America/Mexico_City", await repo.ObtenerZonaHorariaSucursalAsync(CancellationToken.None));
    }

    [Fact(DisplayName = "017/RF-10: el pago se guarda y se lee")]
    public async Task El_pago_se_guarda_y_se_lee()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "tab-rf10");
        var id = await SembrarAsync(cadena, r, s, Ahora, EstadoPedido.ListaParaEntrega);
        var pagadoEn = Ahora.AddMinutes(12);

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s))
        {
            var repo = new PedidoRepository(ctx);
            var pedido = (await repo.ObtenerPorIdAsync(id, CancellationToken.None))!;
            Assert.False(pedido.Pagado);
            Assert.Null(pedido.PagadoEn);
            pedido.MarcarPagado(pagadoEn);
            await repo.GuardarCambiosAsync(CancellationToken.None);
        }

        await using var lectura = PostgresFixture.CrearContexto(cadena, r, s);
        var leido = (await new PedidoRepository(lectura).ObtenerPorIdAsync(id, CancellationToken.None))!;
        Assert.True(leido.Pagado);
        Assert.Equal(pagadoEn, leido.PagadoEn);
    }

    [Fact(DisplayName = "017/RNF-05: guardar un pedido cambiado por otro contexto lanza ConflictoConcurrenciaException y tras descartar se puede reaplicar")]
    public async Task Guardar_un_pedido_cambiado_por_otro_contexto_lanza_conflicto_y_tras_descartar_se_reaplica()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "tab-rnf05");
        var id = await SembrarAsync(cadena, r, s, Ahora, EstadoPedido.ListaParaEntrega);
        var primero = Ahora.AddMinutes(10);
        var segundo = Ahora.AddMinutes(11);

        await using var ctxA = PostgresFixture.CrearContexto(cadena, r, s);
        await using var ctxB = PostgresFixture.CrearContexto(cadena, r, s);
        var repoA = new PedidoRepository(ctxA);
        var repoB = new PedidoRepository(ctxB);
        var pedidoA = (await repoA.ObtenerPorIdAsync(id, CancellationToken.None))!;
        var pedidoB = (await repoB.ObtenerPorIdAsync(id, CancellationToken.None))!;

        pedidoA.MarcarPagado(primero);
        await repoA.GuardarCambiosAsync(CancellationToken.None);

        pedidoB.MarcarPagado(segundo);
        await Assert.ThrowsAsync<ConflictoConcurrenciaException>(() => repoB.GuardarCambiosAsync(CancellationToken.None));

        // Tras descartar, se relee la versión vigente: ya está pagado y PagadoEn no cambia.
        repoB.DescartarCambios();
        var recargado = (await repoB.ObtenerPorIdAsync(id, CancellationToken.None))!;
        Assert.True(recargado.Pagado);
        Assert.Equal(primero, recargado.PagadoEn);
        recargado.Entregar();
        await repoB.GuardarCambiosAsync(CancellationToken.None);

        await using var lectura = PostgresFixture.CrearContexto(cadena, r, s);
        var final = (await new PedidoRepository(lectura).ObtenerPorIdAsync(id, CancellationToken.None))!;
        Assert.Equal(EstadoPedido.Entregada, final.Estado);
        Assert.Equal(primero, final.PagadoEn);
    }

    [Fact(DisplayName = "022/RF-05: ObtenerDatosTicketSucursalAsync devuelve el nombre y la zona horaria de la sucursal del contexto")]
    public async Task Datos_de_la_sucursal_para_el_ticket()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "tab-022-sucursal");

        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var datos = await new PedidoRepository(ctx).ObtenerDatosTicketSucursalAsync(CancellationToken.None);

        var esperado = await ctx.Sucursales.AsNoTracking().SingleAsync(x => x.Id == s);
        Assert.Equal(esperado.Nombre, datos.Nombre);
        Assert.False(string.IsNullOrWhiteSpace(datos.Nombre));
        Assert.Equal("America/Mexico_City", datos.ZonaHoraria);
    }
}
