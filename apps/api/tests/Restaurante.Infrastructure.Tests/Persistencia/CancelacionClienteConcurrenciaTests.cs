using Microsoft.EntityFrameworkCore;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Pedidos.CancelarPedidoCliente;
using Restaurante.Application.Features.Pedidos.ExpirarPedidosPendientes;
using Restaurante.Application.Features.Pedidos.ObtenerPedidoPublico;
using Restaurante.Domain.Pedidos;
using Restaurante.Infrastructure.Persistencia;

namespace Restaurante.Infrastructure.Tests.Persistencia;

/// <summary>
/// La cancelación del cliente contra la expiración masiva (<c>ExecuteUpdate</c>, sin pasar por el agregado) con los
/// handlers y repositorios reales sobre PostgreSQL (018/RNF-05). La carrera se intercala de forma determinista: el
/// handler lee el pedido vigente y, justo antes de guardar, la expiración completa su vuelta.
/// </summary>
[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class CancelacionClienteConcurrenciaTests(PostgresFixture postgres)
{
    /// <summary>Hora de registro del pedido: la de la semilla menos 20 minutos.</summary>
    private static readonly DateTimeOffset CreadoEn = SemillaVerificacion.Ahora.AddMinutes(-20);

    private static readonly DateTimeOffset A14m59s = CreadoEn + Pedido.PlazoConfirmacion - TimeSpan.FromSeconds(1);
    private static readonly DateTimeOffset A15m01s = CreadoEn + Pedido.PlazoConfirmacion + TimeSpan.FromSeconds(1);

    [Fact(DisplayName = "018/RNF-05: la expiración masiva y la cancelación del cliente sobre el mismo pedido no dejan un estado mezclado ni dan 500")]
    public async Task Expiracion_masiva_gana_a_la_cancelacion_del_cliente()
    {
        var (cadena, r, s, pedidoId) = await SembrarAsync("rnf05-expira");
        var expirados = 0;

        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        // El cliente lee su pedido vigente a los 14:59; antes de guardar, la expiración (a los 15:01) lo marca Expirada.
        var verificaciones = new GuardadoIntercalado(new VerificacionPedidoRepository(ctx), async () =>
        {
            await using var proceso = PostgresFixture.CrearContexto(cadena);
            expirados = await Expirar(proceso, A15m01s);
        });

        // El token xmin detecta el cambio; el handler recarga, ve Expirada y responde 409 (nunca 500).
        var error = await Assert.ThrowsAsync<ConflictoException>(() => Cancelar(ctx, A14m59s, verificaciones, pedidoId));

        Assert.Equal(1, verificaciones.Intercalados);
        Assert.Equal(1, expirados);
        Assert.Equal("Tu pedido expiró. Vuelve a hacerlo", error.Message);
        var guardado = await LeerAsync(cadena, pedidoId);
        Assert.Equal(EstadoPedido.Expirada, guardado.Estado);
        Assert.Null(guardado.CanceladoEn);
        Assert.Null(guardado.MotivoCancelacion);
        Assert.Null(guardado.CanceladoPorUsuarioId);
    }

    [Fact(DisplayName = "018/RNF-05: si la cancelación del cliente guarda antes que la expiración el pedido queda Cancelada")]
    public async Task Cancelacion_antes_que_la_expiracion_queda_cancelada()
    {
        var (cadena, r, s, pedidoId) = await SembrarAsync("rnf05-cancela");

        PedidoPublicoDto cancelado;
        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s))
        {
            cancelado = await Cancelar(ctx, A14m59s, new VerificacionPedidoRepository(ctx), pedidoId);
        }

        int expirados;
        await using (var proceso = PostgresFixture.CrearContexto(cadena))
        {
            expirados = await Expirar(proceso, A15m01s);
        }

        Assert.Equal("Cancelada", cancelado.Estado);
        Assert.Equal(0, expirados);
        var guardado = await LeerAsync(cadena, pedidoId);
        Assert.Equal(EstadoPedido.Cancelada, guardado.Estado);
        Assert.Equal(A14m59s, guardado.CanceladoEn);
        Assert.Equal(Pedido.MotivoCanceladoPorCliente, guardado.MotivoCancelacion);
        Assert.Null(guardado.CanceladoPorUsuarioId);
    }

    private async Task<(string Cadena, Guid R, Guid S, Guid PedidoId)> SembrarAsync(string slug)
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, slug);
        var pedidoId = await SemillaVerificacion.SembrarPedidoAsync(cadena, r, s, CreadoEn);
        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var repo = new VerificacionPedidoRepository(ctx);
        repo.Agregar(VerificacionPedido.Crear(r, s, pedidoId, "4821", CreadoEn.AddMinutes(5), CreadoEn + Pedido.PlazoConfirmacion));
        await repo.GuardarCambiosAsync(CancellationToken.None);
        return (cadena, r, s, pedidoId);
    }

    private static Task<PedidoPublicoDto> Cancelar(
        RestauranteDbContext ctx, DateTimeOffset ahora, IVerificacionPedidoRepository verificaciones, Guid pedidoId) =>
        new CancelarPedidoClienteHandler(new PedidoRepository(ctx), verificaciones, new RelojFijo(ahora))
            .Handle(new CancelarPedidoClienteCommand(pedidoId), CancellationToken.None);

    private static Task<int> Expirar(RestauranteDbContext ctx, DateTimeOffset ahora) =>
        new ExpirarPedidosPendientesHandler(new PedidoRepository(ctx), new RelojFijo(ahora))
            .Handle(new ExpirarPedidosPendientesCommand(), CancellationToken.None);

    private static async Task<Pedido> LeerAsync(string cadena, Guid pedidoId)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena);
        return await ctx.Pedidos.IgnoreQueryFilters().AsNoTracking().SingleAsync(p => p.Id == pedidoId);
    }

    private sealed class RelojFijo(DateTimeOffset ahora) : IReloj
    {
        public DateTimeOffset Ahora => ahora;
    }

    /// <summary>
    /// Repositorio real que, en su primer guardado, ejecuta antes <paramref name="intercalar"/>: lo que haga ahí la
    /// otra parte queda guardado entre la lectura y el guardado del handler.
    /// </summary>
    private sealed class GuardadoIntercalado(IVerificacionPedidoRepository real, Func<Task> intercalar)
        : IVerificacionPedidoRepository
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

        public Task<VerificacionPedido?> ObtenerPorPedidoAsync(Guid pedidoId, CancellationToken ct) =>
            real.ObtenerPorPedidoAsync(pedidoId, ct);

        public void Agregar(VerificacionPedido verificacion) => real.Agregar(verificacion);

        public void RegistrarEnvio(EnvioCodigo envio) => real.RegistrarEnvio(envio);

        public Task<int> ContarEnviosRecientesAsync(string telefono, DateTimeOffset desde, CancellationToken ct) =>
            real.ContarEnviosRecientesAsync(telefono, desde, ct);

        public void Recargar() => real.Recargar();
    }
}
