using Microsoft.EntityFrameworkCore;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Pedidos.ConfirmarPedidoWeb;
using Restaurante.Application.Features.Pedidos.ExpirarPedidosPendientes;
using Restaurante.Domain.Pedidos;
using Restaurante.Infrastructure.Persistencia;

namespace Restaurante.Infrastructure.Tests.Persistencia;

/// <summary>
/// Carreras de la confirmación con los handlers y repositorios reales sobre PostgreSQL (016/RNF-02, RF-13). Cada
/// «petición» tiene su propio contexto; la carrera se intercala de forma determinista: el guardado de la primera
/// ejecuta antes, completa, a la otra parte (otra confirmación o la expiración).
/// </summary>
[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class ConcurrenciaConfirmacionIntegracionTests(PostgresFixture postgres)
{
    private const string Codigo = "4821";
    private const string CodigoIncorrecto = "0000";

    /// <summary>Hora de registro del pedido: la de la semilla menos 20 minutos.</summary>
    private static readonly DateTimeOffset CreadoEn = SemillaVerificacion.Ahora.AddMinutes(-20);

    private static readonly DateTimeOffset A14m59s = CreadoEn + Pedido.PlazoConfirmacion - TimeSpan.FromSeconds(1);
    private static readonly DateTimeOffset A15m01s = CreadoEn + Pedido.PlazoConfirmacion + TimeSpan.FromSeconds(1);

    [Fact(DisplayName = "016/RNF-02: dos códigos incorrectos simultáneos dejan un intento")]
    public async Task Dos_codigos_incorrectos_simultaneos_dejan_un_intento()
    {
        var (cadena, r, s, pedidoId) = await SembrarAsync("rnf02-handlers");
        var ahora = CreadoEn.AddMinutes(6);

        await using var ctxA = PostgresFixture.CrearContexto(cadena, r, s);
        await using var ctxB = PostgresFixture.CrearContexto(cadena, r, s);
        CodigoIncorrectoException? errorB = null;
        // A lee y verifica; justo antes de guardar, B hace su intento completo y gana el guardado.
        var verificacionesA = new GuardadoIntercalado(new VerificacionPedidoRepository(ctxA), async () =>
            errorB = await Assert.ThrowsAsync<CodigoIncorrectoException>(() =>
                Confirmar(ctxB, ahora, new VerificacionPedidoRepository(ctxB), pedidoId, CodigoIncorrecto)));

        var errorA = await Assert.ThrowsAsync<CodigoIncorrectoException>(() =>
            Confirmar(ctxA, ahora, verificacionesA, pedidoId, CodigoIncorrecto));

        Assert.Equal(1, verificacionesA.Intercalados);
        Assert.NotNull(errorB);
        // Sin importar quién guardó primero: uno vio 2 intentos y el otro 1.
        Assert.Equal([1, 2], new[] { errorA.IntentosRestantes, errorB.IntentosRestantes }.Order());
        Assert.Equal(
            ["Código incorrecto. Te quedan 1 intentos", "Código incorrecto. Te quedan 2 intentos"],
            new[] { errorA.Message, errorB.Message }.Order(StringComparer.Ordinal));
        Assert.Equal(1, await IntentosAsync(cadena, pedidoId));
        Assert.Equal(EstadoPedido.PendienteConfirmacion, await EstadoAsync(cadena, pedidoId));
    }

    [Fact(DisplayName = "016/RF-13: confirmar mientras corre la expiración termina en un estado coherente")]
    public async Task Confirmar_mientras_corre_la_expiracion_gana_la_expiracion()
    {
        var (cadena, r, s, pedidoId) = await SembrarAsync("rf13-expira");
        var expirados = 0;

        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        // La confirmación lee a los 14:59 con el código correcto; antes de guardar, la expiración (a los 15:01) gana.
        var verificaciones = new GuardadoIntercalado(new VerificacionPedidoRepository(ctx), async () =>
        {
            await using var proceso = PostgresFixture.CrearContexto(cadena);
            expirados = await Expirar(proceso, A15m01s);
        });

        var error = await Assert.ThrowsAsync<ConflictoException>(() =>
            Confirmar(ctx, A14m59s, verificaciones, pedidoId, Codigo));

        Assert.Equal(1, verificaciones.Intercalados);
        Assert.Equal(1, expirados);
        Assert.Equal("Tu pedido expiró. Vuelve a hacerlo", error.Message);
        Assert.Equal(EstadoPedido.Expirada, await EstadoAsync(cadena, pedidoId));
    }

    [Fact(DisplayName = "016/RF-13: si la confirmación guarda antes que la expiración el pedido queda Confirmada")]
    public async Task Confirmar_antes_que_la_expiracion_queda_confirmada()
    {
        var (cadena, r, s, pedidoId) = await SembrarAsync("rf13-confirma");

        PedidoConfirmadoDto confirmado;
        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s))
        {
            confirmado = await Confirmar(ctx, A14m59s, new VerificacionPedidoRepository(ctx), pedidoId, Codigo);
        }

        int expirados;
        await using (var proceso = PostgresFixture.CrearContexto(cadena))
        {
            expirados = await Expirar(proceso, A15m01s);
        }

        Assert.Equal("Confirmada", confirmado.Estado);
        Assert.Equal(0, expirados);
        Assert.Equal(EstadoPedido.Confirmada, await EstadoAsync(cadena, pedidoId));
    }

    private async Task<(string Cadena, Guid R, Guid S, Guid PedidoId)> SembrarAsync(string slug)
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, slug);
        var pedidoId = await SemillaVerificacion.SembrarPedidoAsync(cadena, r, s, CreadoEn);
        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var repo = new VerificacionPedidoRepository(ctx);
        // Código generado a los 5 minutos: vence con el pedido, a los 15.
        repo.Agregar(VerificacionPedido.Crear(r, s, pedidoId, Codigo, CreadoEn.AddMinutes(5), CreadoEn + Pedido.PlazoConfirmacion));
        await repo.GuardarCambiosAsync(CancellationToken.None);
        return (cadena, r, s, pedidoId);
    }

    private static Task<PedidoConfirmadoDto> Confirmar(
        RestauranteDbContext ctx, DateTimeOffset ahora, IVerificacionPedidoRepository verificaciones, Guid pedidoId, string codigo) =>
        new ConfirmarPedidoWebHandler(new PedidoRepository(ctx), verificaciones, new RelojFijo(ahora), new NotificadorNulo(),
            new Restaurante.Application.Features.Impresion.CreadorTrabajosImpresion(
                new DispositivoImpresionRepository(ctx), new TrabajoImpresionRepository(ctx), new RelojFijo(ahora)),
            new NotificadorImpresionNulo(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ConfirmarPedidoWebHandler>.Instance)
            .Handle(new ConfirmarPedidoWebCommand(pedidoId, codigo), CancellationToken.None);

    private static Task<int> Expirar(RestauranteDbContext ctx, DateTimeOffset ahora) =>
        new ExpirarPedidosPendientesHandler(new PedidoRepository(ctx), new RelojFijo(ahora))
            .Handle(new ExpirarPedidosPendientesCommand(), CancellationToken.None);

    private static async Task<EstadoPedido> EstadoAsync(string cadena, Guid pedidoId)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena);
        return await ctx.Pedidos.IgnoreQueryFilters().Where(p => p.Id == pedidoId).Select(p => p.Estado).SingleAsync();
    }

    private static async Task<int> IntentosAsync(string cadena, Guid pedidoId)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena);
        return await ctx.Set<VerificacionPedido>().IgnoreQueryFilters().AsNoTracking()
            .Where(v => v.PedidoId == pedidoId).Select(v => v.IntentosRestantes).SingleAsync();
    }

    private sealed class RelojFijo(DateTimeOffset ahora) : IReloj
    {
        public DateTimeOffset Ahora => ahora;
    }

    /// <summary>
    /// Repositorio real que, en su primer guardado, ejecuta antes <paramref name="intercalar"/>: lo que haga ahí la
    /// otra parte queda guardado entre la lectura y el guardado de este handler.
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

    /// <summary>Notificador de impresión (021) que no hace nada: estas pruebas miden sólo la concurrencia.</summary>
    private sealed class NotificadorImpresionNulo : INotificadorImpresion
    {
        public Task NuevoPedidoGuardadoAsync(Guid restauranteId, Guid sucursalId, Guid pedidoId, CancellationToken ct) =>
            Task.CompletedTask;
    }

    /// <summary>Notificador del tablero (017) que no hace nada: estas pruebas miden sólo la concurrencia.</summary>
    private sealed class NotificadorNulo : INotificadorTablero
    {
        public Task PedidoCambioAsync(
            Guid restauranteId, Guid sucursalId, Guid pedidoId, TipoCambioTablero tipo, CancellationToken ct) =>
            Task.CompletedTask;
    }
}
