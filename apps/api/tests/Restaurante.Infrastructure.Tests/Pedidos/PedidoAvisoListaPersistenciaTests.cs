using Restaurante.Domain.Pedidos;
using Restaurante.Infrastructure.Persistencia;
using Restaurante.Infrastructure.Tests.Persistencia;

namespace Restaurante.Infrastructure.Tests.Pedidos;

/// <summary>Persistencia de la marca de aviso de lista fallido (020/RF-05).</summary>
[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class PedidoAvisoListaPersistenciaTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Ahora = SemillaVerificacion.Ahora;
    private static int _numero = 7000;

    private static Pedido NuevoPedido(Guid restauranteId, Guid sucursalId)
    {
        var lineas = new List<LineaValidada>
        {
            new(new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Tacos al pastor", "Orden", false, 130m, []), [], 1, 130m),
        };
        return Pedido.Crear(restauranteId, sucursalId, Interlocked.Increment(ref _numero),
            DateOnly.FromDateTime(Ahora.UtcDateTime), CanalPedido.Web, "José Ñúñez", SemillaVerificacion.Telefono,
            lineas, Guid.NewGuid(), Ahora);
    }

    private static async Task GuardarAsync(string cadena, Guid r, Guid s, Pedido pedido)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var repo = new PedidoRepository(ctx);
        repo.Agregar(pedido);
        await repo.GuardarCambiosAsync(CancellationToken.None);
    }

    [Fact(DisplayName = "020/RF-05: la marca de aviso de lista fallido se guarda y se lee")]
    public async Task La_marca_se_guarda_y_se_lee()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "avl-rf05");
        var marcado = NuevoPedido(r, s);
        marcado.MarcarAvisoListaFallido();
        var sinMarcar = NuevoPedido(r, s);
        await GuardarAsync(cadena, r, s, marcado);
        await GuardarAsync(cadena, r, s, sinMarcar);

        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var repo = new PedidoRepository(ctx);
        Assert.True((await repo.ObtenerPorIdAsync(marcado.Id, CancellationToken.None))!.AvisoListaFallido);
        Assert.False((await repo.ObtenerPorIdAsync(sinMarcar.Id, CancellationToken.None))!.AvisoListaFallido);
    }
}
