using Microsoft.EntityFrameworkCore;
using Npgsql;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Sucursales;
using Restaurante.Infrastructure.Persistencia;

namespace Restaurante.Infrastructure.Tests.Persistencia;

/// <summary>Siembra común de las pruebas de integración de la 016: base migrada, sucursales y pedidos web.</summary>
internal static class SemillaVerificacion
{
    public static readonly DateTimeOffset Ahora = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);
    public const string Telefono = "+525512345678";

    private static int _consecutivo;

    public static async Task<string> BaseMigradaAsync(PostgresFixture postgres)
    {
        // Sin pool: cada prueba abre su propia base (ver PedidosIntegracionTests).
        var cadena = new NpgsqlConnectionStringBuilder(await postgres.CrearBaseAsync()) { Pooling = false }.ConnectionString;
        await using var ctx = PostgresFixture.CrearContexto(cadena);
        await new AplicadorMigraciones(ctx).AplicarAsync(true, CancellationToken.None);
        return cadena;
    }

    /// <summary>Restaurante nuevo con una sucursal; WhatsApp y prefijo únicos.</summary>
    public static async Task<(Guid RestauranteId, Guid SucursalId)> SembrarAsync(string cadena, string slug)
    {
        var restauranteId = await PostgresFixture.SembrarRestauranteAsync(cadena, slug);
        return (restauranteId, await SembrarSucursalAsync(cadena, restauranteId, "centro"));
    }

    public static async Task<Guid> SembrarSucursalAsync(string cadena, Guid restauranteId, string slug)
    {
        var n = Interlocked.Increment(ref _consecutivo) + 300;
        var prefijo = $"{(char)('A' + n / 26 % 26)}{(char)('A' + n % 26)}";
        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId);
        var sucursal = Sucursal.Crear(
            restauranteId,
            slug,
            new DatosSucursal(slug, "Calle 1", "+525511111111", $"+5266{n:D8}", null, prefijo, ZonasHorarias.PorDefecto),
            Ahora);
        var repo = new SucursalRepository(ctx);
        repo.Agregar(sucursal, HorarioDia.SemanaCerrada(restauranteId, sucursal.Id));
        await repo.GuardarCambiosAsync(CancellationToken.None);
        return sucursal.Id;
    }

    /// <summary>Guarda un pedido creado en <paramref name="creadoEn"/>, opcionalmente ya confirmado.</summary>
    public static async Task<Guid> SembrarPedidoAsync(
        string cadena, Guid restauranteId, Guid sucursalId, DateTimeOffset creadoEn,
        CanalPedido canal = CanalPedido.Web, bool confirmado = false)
    {
        var linea = new LineaValidada(
            new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Tacos al pastor", "Orden", false, 130m, []), [], 1, 130m);
        var pedido = Pedido.Crear(restauranteId, sucursalId, Interlocked.Increment(ref _consecutivo),
            DateOnly.FromDateTime(creadoEn.UtcDateTime), canal, "José Ñúñez", Telefono, [linea], Guid.NewGuid(), creadoEn);
        if (confirmado)
        {
            pedido.Confirmar();
        }

        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId);
        var repo = new PedidoRepository(ctx);
        repo.Agregar(pedido);
        await repo.GuardarCambiosAsync(CancellationToken.None);
        return pedido.Id;
    }

    public static VerificacionPedidoRepository Repo(RestauranteDbContext ctx) => new(ctx);
}

[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class VerificacionPedidoRepositoryTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Ahora = SemillaVerificacion.Ahora;

    private static async Task<Guid> SembrarVerificacionAsync(string cadena, Guid restauranteId, Guid sucursalId, Guid pedidoId)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId);
        var repo = SemillaVerificacion.Repo(ctx);
        var verificacion = VerificacionPedido.Crear(
            restauranteId, sucursalId, pedidoId, "1234", Ahora, Ahora + Pedido.PlazoConfirmacion);
        repo.Agregar(verificacion);
        await repo.GuardarCambiosAsync(CancellationToken.None);
        return verificacion.Id;
    }

    [Fact(DisplayName = "016/RNF-02: dos intentos simultáneos descuentan dos")]
    public async Task Dos_intentos_simultaneos_descuentan_dos()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (restauranteId, sucursalId) = await SemillaVerificacion.SembrarAsync(cadena, "rnf02");
        var pedidoId = await SemillaVerificacion.SembrarPedidoAsync(cadena, restauranteId, sucursalId, Ahora);
        await SembrarVerificacionAsync(cadena, restauranteId, sucursalId, pedidoId);

        await using var ctxA = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId);
        await using var ctxB = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId);
        var repoA = SemillaVerificacion.Repo(ctxA);
        var repoB = SemillaVerificacion.Repo(ctxB);

        // Ambos leen la misma versión (3 intentos) antes de que ninguno guarde.
        var vA = (await repoA.ObtenerPorPedidoAsync(pedidoId, CancellationToken.None))!;
        var vB = (await repoB.ObtenerPorPedidoAsync(pedidoId, CancellationToken.None))!;
        vA.Verificar("0000", Ahora);
        vB.Verificar("0000", Ahora);

        await repoA.GuardarCambiosAsync(CancellationToken.None);
        await Assert.ThrowsAsync<ConflictoConcurrenciaException>(() => repoB.GuardarCambiosAsync(CancellationToken.None));

        // Tras recargar, el segundo intento se aplica sobre la versión nueva.
        repoB.Recargar();
        var recargada = (await repoB.ObtenerPorPedidoAsync(pedidoId, CancellationToken.None))!;
        Assert.Equal(2, recargada.IntentosRestantes);
        recargada.Verificar("0000", Ahora);
        await repoB.GuardarCambiosAsync(CancellationToken.None);

        await using var lectura = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId);
        var final = await lectura.Set<VerificacionPedido>().AsNoTracking().SingleAsync(v => v.PedidoId == pedidoId);
        Assert.Equal(1, final.IntentosRestantes);
    }

    [Fact(DisplayName = "016/RNF-02: dos altas simultáneas de la verificación del mismo pedido chocan como concurrencia")]
    public async Task Dos_altas_simultaneas_chocan_como_concurrencia()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (restauranteId, sucursalId) = await SemillaVerificacion.SembrarAsync(cadena, "rnf02-alta");
        // Pedido de la 015: sin verificación; dos reenvíos simultáneos la crean a la vez.
        var pedidoId = await SemillaVerificacion.SembrarPedidoAsync(cadena, restauranteId, sucursalId, Ahora);

        await using var ctxA = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId);
        await using var ctxB = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId);
        var repoA = SemillaVerificacion.Repo(ctxA);
        var repoB = SemillaVerificacion.Repo(ctxB);
        Assert.Null(await repoA.ObtenerPorPedidoAsync(pedidoId, CancellationToken.None));
        Assert.Null(await repoB.ObtenerPorPedidoAsync(pedidoId, CancellationToken.None));
        repoA.Agregar(VerificacionPedido.Crear(restauranteId, sucursalId, pedidoId, "1111", Ahora, Ahora + Pedido.PlazoConfirmacion));
        repoB.Agregar(VerificacionPedido.Crear(restauranteId, sucursalId, pedidoId, "2222", Ahora, Ahora + Pedido.PlazoConfirmacion));

        await repoA.GuardarCambiosAsync(CancellationToken.None);
        await Assert.ThrowsAsync<ConflictoConcurrenciaException>(() => repoB.GuardarCambiosAsync(CancellationToken.None));

        // Tras recargar, el segundo ve la verificación ya creada y puede renovarla.
        repoB.Recargar();
        var existente = (await repoB.ObtenerPorPedidoAsync(pedidoId, CancellationToken.None))!;
        existente.Renovar("3333", Ahora, Ahora + Pedido.PlazoConfirmacion);
        await repoB.GuardarCambiosAsync(CancellationToken.None);

        await using var lectura = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId);
        var final = await lectura.Set<VerificacionPedido>().AsNoTracking().SingleAsync(v => v.PedidoId == pedidoId);
        Assert.True(CodigoVerificacion.Coincide("3333", final.Sal, final.HashCodigo));
    }

    [Fact(DisplayName = "016/RF-11: cuenta sólo los envíos con éxito de la última hora del restaurante")]
    public async Task Cuenta_envios_con_exito_de_la_ultima_hora_del_restaurante()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (restauranteId, sucursalId) = await SemillaVerificacion.SembrarAsync(cadena, "rf11");
        var (otroRestauranteId, otraSucursalId) = await SemillaVerificacion.SembrarAsync(cadena, "rf11-otro");
        var pedidoId = await SemillaVerificacion.SembrarPedidoAsync(cadena, restauranteId, sucursalId, Ahora);
        var pedidoOtroId = await SemillaVerificacion.SembrarPedidoAsync(cadena, otroRestauranteId, otraSucursalId, Ahora);
        const string telefono = SemillaVerificacion.Telefono;

        await using (var ctx = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId))
        {
            var repo = SemillaVerificacion.Repo(ctx);
            repo.RegistrarEnvio(EnvioCodigo.Crear(restauranteId, sucursalId, pedidoId, telefono, Ahora.AddMinutes(-59), true));
            repo.RegistrarEnvio(EnvioCodigo.Crear(restauranteId, sucursalId, pedidoId, telefono, Ahora.AddMinutes(-61), true));
            repo.RegistrarEnvio(EnvioCodigo.Crear(restauranteId, sucursalId, pedidoId, telefono, Ahora.AddMinutes(-5), false));
            await repo.GuardarCambiosAsync(CancellationToken.None);
        }

        await using (var ctx = PostgresFixture.CrearContexto(cadena, otroRestauranteId, otraSucursalId))
        {
            var repo = SemillaVerificacion.Repo(ctx);
            repo.RegistrarEnvio(EnvioCodigo.Crear(otroRestauranteId, otraSucursalId, pedidoOtroId, telefono, Ahora.AddMinutes(-5), true));
            await repo.GuardarCambiosAsync(CancellationToken.None);
        }

        await using var consulta = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId);
        Assert.Equal(1, await SemillaVerificacion.Repo(consulta)
            .ContarEnviosRecientesAsync(telefono, Ahora.AddMinutes(-60), CancellationToken.None));
    }

    [Fact(DisplayName = "016/RF-11: el límite por teléfono suma los envíos de todas las sucursales del restaurante")]
    public async Task Cuenta_envios_de_todas_las_sucursales()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (restauranteId, sucursalId) = await SemillaVerificacion.SembrarAsync(cadena, "rf11s");
        var otraSucursalId = await SemillaVerificacion.SembrarSucursalAsync(cadena, restauranteId, "norte");
        var pedidoId = await SemillaVerificacion.SembrarPedidoAsync(cadena, restauranteId, otraSucursalId, Ahora);
        const string telefono = SemillaVerificacion.Telefono;

        await using (var ctx = PostgresFixture.CrearContexto(cadena, restauranteId, otraSucursalId))
        {
            var repo = SemillaVerificacion.Repo(ctx);
            repo.RegistrarEnvio(EnvioCodigo.Crear(restauranteId, otraSucursalId, pedidoId, telefono, Ahora.AddMinutes(-5), true));
            await repo.GuardarCambiosAsync(CancellationToken.None);
        }

        await using var consulta = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId);
        Assert.Equal(1, await SemillaVerificacion.Repo(consulta)
            .ContarEnviosRecientesAsync(telefono, Ahora.AddMinutes(-60), CancellationToken.None));
    }

    [Fact(DisplayName = "016/RNF-03: la verificación de otro restaurante no se encuentra")]
    public async Task Verificacion_de_otro_restaurante_no_se_encuentra()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (restauranteId, sucursalId) = await SemillaVerificacion.SembrarAsync(cadena, "rnf03");
        var (otroRestauranteId, otraSucursalId) = await SemillaVerificacion.SembrarAsync(cadena, "rnf03-otro");
        var otraSucursalMismoRestaurante = await SemillaVerificacion.SembrarSucursalAsync(cadena, restauranteId, "norte");
        var pedidoId = await SemillaVerificacion.SembrarPedidoAsync(cadena, restauranteId, sucursalId, Ahora);
        await SembrarVerificacionAsync(cadena, restauranteId, sucursalId, pedidoId);

        await using (var ctx = PostgresFixture.CrearContexto(cadena, otroRestauranteId, otraSucursalId))
        {
            Assert.Null(await SemillaVerificacion.Repo(ctx).ObtenerPorPedidoAsync(pedidoId, CancellationToken.None));
            Assert.Null(await new PedidoRepository(ctx).ObtenerPorIdAsync(pedidoId, CancellationToken.None));
        }

        await using (var ctx = PostgresFixture.CrearContexto(cadena, restauranteId, otraSucursalMismoRestaurante))
        {
            Assert.Null(await SemillaVerificacion.Repo(ctx).ObtenerPorPedidoAsync(pedidoId, CancellationToken.None));
            Assert.Null(await new PedidoRepository(ctx).ObtenerPorIdAsync(pedidoId, CancellationToken.None));
        }

        await using (var ctx = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId))
        {
            Assert.NotNull(await SemillaVerificacion.Repo(ctx).ObtenerPorPedidoAsync(pedidoId, CancellationToken.None));
            Assert.NotNull(await new PedidoRepository(ctx).ObtenerPorIdAsync(pedidoId, CancellationToken.None));
        }
    }
}
