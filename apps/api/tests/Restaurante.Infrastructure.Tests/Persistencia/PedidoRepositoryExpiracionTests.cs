using Microsoft.EntityFrameworkCore;
using Restaurante.Domain.Pedidos;
using Restaurante.Infrastructure.Persistencia;

namespace Restaurante.Infrastructure.Tests.Persistencia;

[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class PedidoRepositoryExpiracionTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Ahora = SemillaVerificacion.Ahora;

    [Fact(DisplayName = "016/RF-12: expira sólo los pedidos web pendientes de más de 15 minutos de todos los restaurantes")]
    public async Task Expira_solo_pendientes_web_vencidos_de_todos_los_restaurantes()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r1, s1) = await SemillaVerificacion.SembrarAsync(cadena, "rf12-a");
        var (r2, s2) = await SemillaVerificacion.SembrarAsync(cadena, "rf12-b");
        var hace20 = Ahora.AddMinutes(-20);

        var vencido1 = await SemillaVerificacion.SembrarPedidoAsync(cadena, r1, s1, hace20);
        var vencido2 = await SemillaVerificacion.SembrarPedidoAsync(cadena, r2, s2, hace20);
        var confirmado = await SemillaVerificacion.SembrarPedidoAsync(cadena, r1, s1, hace20, confirmado: true);
        var reciente = await SemillaVerificacion.SembrarPedidoAsync(cadena, r2, s2, Ahora.AddMinutes(-14));
        var bot = await SemillaVerificacion.SembrarPedidoAsync(cadena, r1, s1, hace20, CanalPedido.WhatsAppBot);

        // El proceso en segundo plano no tiene restaurante ni sucursal en el contexto.
        int expirados;
        await using (var ctx = PostgresFixture.CrearContexto(cadena))
        {
            expirados = await new PedidoRepository(ctx)
                .ExpirarPendientesAsync(Ahora - Pedido.PlazoConfirmacion, CancellationToken.None);
        }

        Assert.Equal(2, expirados);
        Assert.Equal(EstadoPedido.Expirada, await EstadoAsync(cadena, vencido1));
        Assert.Equal(EstadoPedido.Expirada, await EstadoAsync(cadena, vencido2));
        Assert.Equal(EstadoPedido.Confirmada, await EstadoAsync(cadena, confirmado));
        Assert.Equal(EstadoPedido.PendienteConfirmacion, await EstadoAsync(cadena, reciente));
        Assert.Equal(EstadoPedido.PendienteConfirmacion, await EstadoAsync(cadena, bot));
    }

    [Fact(DisplayName = "016/RF-12: confirmar un pedido que el proceso ya expiró choca por concurrencia")]
    public async Task Confirmar_tras_expirar_choca_por_concurrencia()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "rf12-c");
        var pedidoId = await SemillaVerificacion.SembrarPedidoAsync(cadena, r, s, Ahora.AddMinutes(-20));

        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var pedido = (await new PedidoRepository(ctx).ObtenerPorIdAsync(pedidoId, CancellationToken.None))!;
        pedido.Confirmar();

        await using (var proceso = PostgresFixture.CrearContexto(cadena))
        {
            await new PedidoRepository(proceso).ExpirarPendientesAsync(Ahora - Pedido.PlazoConfirmacion, CancellationToken.None);
        }

        var repo = SemillaVerificacion.Repo(ctx);
        await Assert.ThrowsAsync<Restaurante.Application.Comun.Excepciones.ConflictoConcurrenciaException>(
            () => repo.GuardarCambiosAsync(CancellationToken.None));
        repo.Recargar();
        var recargado = (await new PedidoRepository(ctx).ObtenerPorIdAsync(pedidoId, CancellationToken.None))!;
        Assert.Equal(EstadoPedido.Expirada, recargado.Estado);
    }

    private static async Task<EstadoPedido> EstadoAsync(string cadena, Guid pedidoId)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena);
        return await ctx.Pedidos.IgnoreQueryFilters().Where(p => p.Id == pedidoId).Select(p => p.Estado).SingleAsync();
    }
}
