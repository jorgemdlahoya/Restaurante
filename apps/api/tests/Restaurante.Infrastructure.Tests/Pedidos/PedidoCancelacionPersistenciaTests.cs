using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Restaurante.Domain.Pedidos;
using Restaurante.Infrastructure.Persistencia;
using Restaurante.Infrastructure.Tests.Persistencia;

namespace Restaurante.Infrastructure.Tests.Pedidos;

/// <summary>Persistencia de la cancelación de pedidos (018/RF-04, RF-15).</summary>
[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class PedidoCancelacionPersistenciaTests(PostgresFixture postgres)
{
    private const string MigracionAnterior = "20261210134541_RellenarOrdenOpciones";
    private static readonly DateTimeOffset Ahora = SemillaVerificacion.Ahora;
    private static int _numero = 5000;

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

    [Fact(DisplayName = "018/RF-04: un pedido cancelado en caja se guarda y se lee con fecha, usuario, motivo y pago")]
    public async Task Cancelado_en_caja_se_guarda_y_se_lee()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "can-rf04");
        var pedido = NuevoPedido(r, s);
        pedido.Confirmar();
        pedido.MarcarPagado(Ahora.AddMinutes(5));
        var usuario = Guid.NewGuid();
        var canceladoEn = Ahora.AddMinutes(9);
        pedido.CancelarEnCaja("Se agotó un ingrediente", usuario, canceladoEn);
        await GuardarAsync(cadena, r, s, pedido);

        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var leido = (await new PedidoRepository(ctx).ObtenerPorIdAsync(pedido.Id, CancellationToken.None))!;
        Assert.Equal(EstadoPedido.Cancelada, leido.Estado);
        Assert.Equal(canceladoEn, leido.CanceladoEn);
        Assert.Equal(usuario, leido.CanceladoPorUsuarioId);
        Assert.Equal("Se agotó un ingrediente", leido.MotivoCancelacion);
        Assert.True(leido.Pagado);
        Assert.Equal(Ahora.AddMinutes(5), leido.PagadoEn);
    }

    [Fact(DisplayName = "018/RF-15: un pedido cancelado por el cliente se guarda con usuario nulo")]
    public async Task Cancelado_por_el_cliente_se_guarda_con_usuario_nulo()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "can-rf15");
        var pedido = NuevoPedido(r, s);
        var canceladoEn = Ahora.AddMinutes(2);
        pedido.CancelarPorCliente(canceladoEn);
        await GuardarAsync(cadena, r, s, pedido);

        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var leido = (await new PedidoRepository(ctx).ObtenerPorIdAsync(pedido.Id, CancellationToken.None))!;
        Assert.Equal(EstadoPedido.Cancelada, leido.Estado);
        Assert.Equal(canceladoEn, leido.CanceladoEn);
        Assert.Null(leido.CanceladoPorUsuarioId);
        Assert.Equal(Pedido.MotivoCanceladoPorCliente, leido.MotivoCancelacion);
    }

    [Fact(DisplayName = "018/RF-04: la migración deja nulas las columnas de cancelación de los pedidos existentes")]
    public async Task La_migracion_deja_nulas_las_columnas_de_los_pedidos_existentes()
    {
        var cadena = new NpgsqlConnectionStringBuilder(await postgres.CrearBaseAsync()) { Pooling = false }.ConnectionString;
        await using (var ctx = PostgresFixture.CrearContexto(cadena))
            await ctx.GetService<IMigrator>().MigrateAsync(MigracionAnterior);

        var id = Guid.NewGuid();
        await using (var conexion = new NpgsqlConnection(cadena))
        {
            await conexion.OpenAsync();
            // Sólo se prueba el pedido: se omiten las claves foráneas hacia restaurante y sucursal.
            await using var cmd = new NpgsqlCommand(
                "SET session_replication_role = replica; " +
                "INSERT INTO pedidos (id, restaurante_id, sucursal_id, numero, fecha_local, canal, estado, nombre_cliente, " +
                "telefono_cliente, total, creado_en, clave_idempotencia) " +
                "VALUES (@id, @r, @s, 1, DATE '2026-12-10', 'Web', 'Confirmada', 'Ana', '+525512345678', 130, now(), @k)", conexion);
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("r", Guid.NewGuid());
            cmd.Parameters.AddWithValue("s", Guid.NewGuid());
            cmd.Parameters.AddWithValue("k", Guid.NewGuid());
            await cmd.ExecuteNonQueryAsync();
        }

        await using (var ctx = PostgresFixture.CrearContexto(cadena))
            await ctx.GetService<IMigrator>().MigrateAsync();

        await using var lectura = new NpgsqlConnection(cadena);
        await lectura.OpenAsync();
        await using var consulta = new NpgsqlCommand(
            "SELECT cancelado_en, cancelado_por_usuario_id, motivo_cancelacion FROM pedidos WHERE id = @id", lectura);
        consulta.Parameters.AddWithValue("id", id);
        await using var lector = await consulta.ExecuteReaderAsync();
        Assert.True(await lector.ReadAsync());
        Assert.True(lector.IsDBNull(0));
        Assert.True(lector.IsDBNull(1));
        Assert.True(lector.IsDBNull(2));
    }
}
