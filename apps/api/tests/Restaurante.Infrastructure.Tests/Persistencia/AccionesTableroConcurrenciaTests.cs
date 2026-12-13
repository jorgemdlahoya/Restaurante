using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Tablero.Acciones;
using Restaurante.Domain.Pedidos;
using Restaurante.Infrastructure.Persistencia;

namespace Restaurante.Infrastructure.Tests.Persistencia;

/// <summary>
/// Dos cajeros pulsan «Pagado» o «Entregada» a la vez sobre el mismo pedido, con los handlers y repositorios reales
/// sobre PostgreSQL (017/RNF-05, Foco 1). Cada «petición» tiene su propio contexto; la carrera se intercala de forma
/// determinista: el guardado de la primera ejecuta antes, completa, la acción de la otra.
/// </summary>
[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class AccionesTableroConcurrenciaTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset CreadoEn = SemillaVerificacion.Ahora.AddMinutes(-20);
    private static readonly DateTimeOffset PrimerCobro = SemillaVerificacion.Ahora.AddMinutes(1);
    private static readonly DateTimeOffset SegundoCobro = SemillaVerificacion.Ahora.AddMinutes(2);

    [Fact(DisplayName = "017/RNF-05: dos cobros y dos entregas simultáneos terminan coherentes sin 500")]
    public async Task Dos_cobros_y_dos_entregas_simultaneos_terminan_coherentes_sin_500()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "rnf05-acciones");
        var pedidoId = await SembrarListaAsync(cadena, r, s);

        // Cobros: el cajero A lee y aplica; antes de guardar, el cajero B cobra completo (a PrimerCobro) y guarda.
        await using var ctxA = PostgresFixture.CrearContexto(cadena, r, s);
        await using var ctxB = PostgresFixture.CrearContexto(cadena, r, s);
        var repoA = new GuardadoIntercalado(new PedidoRepository(ctxA), () => CobrarAsync(ctxB, PrimerCobro, pedidoId));
        var cobroA = await CobrarAsync(ctxA, SegundoCobro, pedidoId, repoA);

        Assert.Equal(1, repoA.Intercalados);
        Assert.True(cobroA.Pagado);
        Assert.Equal(PrimerCobro, cobroA.PagadoEn);
        var tras = await LeerAsync(cadena, pedidoId);
        Assert.True(tras.Pagado);
        Assert.Equal(PrimerCobro, tras.PagadoEn);
        Assert.Equal(EstadoPedido.ListaParaEntrega, tras.Estado);

        // Entregas: igual; las dos responden Entregada y el pago no cambia.
        await using var ctxC = PostgresFixture.CrearContexto(cadena, r, s);
        await using var ctxD = PostgresFixture.CrearContexto(cadena, r, s);
        var repoC = new GuardadoIntercalado(new PedidoRepository(ctxC), () => EntregarAsync(ctxD, pedidoId));
        var entregaC = await EntregarAsync(ctxC, pedidoId, repoC);

        Assert.Equal(1, repoC.Intercalados);
        Assert.Equal("Entregada", entregaC.Estado);
        var final = await LeerAsync(cadena, pedidoId);
        Assert.Equal(EstadoPedido.Entregada, final.Estado);
        Assert.True(final.Pagado);
        Assert.Equal(PrimerCobro, final.PagadoEn);
    }

    [Fact(DisplayName = "017/RNF-05: cobros y entregas en paralelo nunca fallan y dejan una sola hora de pago")]
    public async Task Cobros_y_entregas_en_paralelo_nunca_fallan()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "rnf05-paralelo");
        var pedidoId = await SembrarListaAsync(cadena, r, s);

        var cobros = Enumerable.Range(0, 2).Select(i => Task.Run(async () =>
        {
            await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
            return await CobrarAsync(ctx, PrimerCobro.AddMinutes(i), pedidoId);
        })).ToList();
        var resultados = await Task.WhenAll(cobros);

        Assert.All(resultados, d => Assert.True(d.Pagado));
        Assert.Single(resultados.Select(d => d.PagadoEn).Distinct());

        var entregas = Enumerable.Range(0, 2).Select(_ => Task.Run(async () =>
        {
            await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
            return await EntregarAsync(ctx, pedidoId);
        })).ToList();
        var entregadas = await Task.WhenAll(entregas);

        Assert.All(entregadas, d => Assert.Equal("Entregada", d.Estado));
        var final = await LeerAsync(cadena, pedidoId);
        Assert.Equal(EstadoPedido.Entregada, final.Estado);
        Assert.Equal(resultados[0].PagadoEn, final.PagadoEn);
    }

    private static async Task<Guid> SembrarListaAsync(string cadena, Guid r, Guid s)
    {
        var pedidoId = await SemillaVerificacion.SembrarPedidoAsync(cadena, r, s, CreadoEn, confirmado: true);
        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var repo = new PedidoRepository(ctx);
        var pedido = await repo.ObtenerPorIdAsync(pedidoId, CancellationToken.None);
        pedido!.IniciarPreparacion();
        pedido.MarcarLista();
        await repo.GuardarCambiosAsync(CancellationToken.None);
        return pedidoId;
    }

    private static Task<AccionTableroDto> CobrarAsync(
        RestauranteDbContext ctx, DateTimeOffset ahora, Guid pedidoId, IPedidoRepository? repo = null) =>
        new MarcarPagadoHandler(Accion(ctx, repo), new ProveedorFijo(ahora))
            .Handle(new MarcarPagadoCommand(pedidoId), CancellationToken.None);

    private static Task<AccionTableroDto> EntregarAsync(RestauranteDbContext ctx, Guid pedidoId, IPedidoRepository? repo = null) =>
        new EntregarPedidoHandler(Accion(ctx, repo)).Handle(new EntregarPedidoCommand(pedidoId), CancellationToken.None);

    private static AccionTablero Accion(RestauranteDbContext ctx, IPedidoRepository? repo) =>
        new(repo ?? new PedidoRepository(ctx), new NotificadorNulo(), NullLogger<AccionTablero>.Instance);

    private static async Task<(EstadoPedido Estado, bool Pagado, DateTimeOffset? PagadoEn)> LeerAsync(string cadena, Guid pedidoId)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena);
        var p = await ctx.Pedidos.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == pedidoId);
        return (p.Estado, p.Pagado, p.PagadoEn);
    }

    private sealed class ProveedorFijo(DateTimeOffset ahora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => ahora;
    }

    /// <summary>Repositorio real que, en su primer guardado, ejecuta antes lo que haga la otra parte.</summary>
    private sealed class GuardadoIntercalado(IPedidoRepository real, Func<Task> intercalar) : IPedidoRepository
    {
        public int Intercalados { get; private set; }

        public async Task GuardarCambiosAsync(CancellationToken ct)
        {
            if (Intercalados == 0)
            {
                Intercalados++;
                await intercalar();
            }

            await real.GuardarCambiosAsync(ct);
        }

        public Task<Pedido?> ObtenerPorClaveAsync(Guid sucursalId, Guid clave, CancellationToken ct) =>
            real.ObtenerPorClaveAsync(sucursalId, clave, ct);

        public Task<int> SiguienteNumeroAsync(Guid sucursalId, DateOnly fechaLocal, CancellationToken ct) =>
            real.SiguienteNumeroAsync(sucursalId, fechaLocal, ct);

        public Task<Pedido?> ObtenerPorIdAsync(Guid id, CancellationToken ct) => real.ObtenerPorIdAsync(id, ct);

        public Task<int> ExpirarPendientesAsync(DateTimeOffset limite, CancellationToken ct) =>
            real.ExpirarPendientesAsync(limite, ct);

        public Task<IReadOnlyList<Pedido>> ListarActivosAsync(IReadOnlyCollection<EstadoPedido> estados, CancellationToken ct) =>
            real.ListarActivosAsync(estados, ct);

        public Task<string?> ObtenerUltimoNombreAsync(Guid restauranteId, string telefono, CancellationToken ct) =>
            real.ObtenerUltimoNombreAsync(restauranteId, telefono, ct);

        public Task<int> ContarDeCanalDesdeAsync(string telefono, CanalPedido canal, DateTimeOffset desde, CancellationToken ct) =>
            real.ContarDeCanalDesdeAsync(telefono, canal, desde, ct);

        public Task<string> ObtenerZonaHorariaSucursalAsync(CancellationToken ct) => real.ObtenerZonaHorariaSucursalAsync(ct);

        public Task<Restaurante.Application.Features.Impresion.Tickets.DatosTicketSucursal> ObtenerDatosTicketSucursalAsync(CancellationToken ct) =>
            real.ObtenerDatosTicketSucursalAsync(ct);

        public void DescartarCambios() => real.DescartarCambios();

        public void Agregar(Pedido pedido) => real.Agregar(pedido);

        public Task<T> EnTransaccionAsync<T>(Func<CancellationToken, Task<T>> trabajo, CancellationToken ct) =>
            real.EnTransaccionAsync(trabajo, ct);
    }

    private sealed class NotificadorNulo : INotificadorTablero
    {
        public Task PedidoCambioAsync(
            Guid restauranteId, Guid sucursalId, Guid pedidoId, TipoCambioTablero tipo, CancellationToken ct) =>
            Task.CompletedTask;
    }
}
