using Microsoft.EntityFrameworkCore;
using Npgsql;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Sucursales;
using Restaurante.Infrastructure.Persistencia;

namespace Restaurante.Infrastructure.Tests.Persistencia;

[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class PedidosIntegracionTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Ahora = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Hoy = new(2030, 1, 1);

    private async Task<string> BaseMigradaAsync()
    {
        // Sin pool: cada prueba abre su propia base y, con pool, dejaría conexiones ociosas que agotan
        // max_connections del contenedor compartido ("too many clients").
        var cadena = new NpgsqlConnectionStringBuilder(await postgres.CrearBaseAsync()) { Pooling = false }.ConnectionString;
        await using var ctx = PostgresFixture.CrearContexto(cadena);
        await new AplicadorMigraciones(ctx).AplicarAsync(true, CancellationToken.None);
        return cadena;
    }

    private static int _consecutivo;

    private static async Task<Guid> SembrarSucursalAsync(string cadena, Guid restauranteId, string slug)
    {
        // WhatsApp y prefijo son únicos entre sucursales: se derivan de un consecutivo.
        var n = Interlocked.Increment(ref _consecutivo);
        var prefijo = $"{(char)('A' + n / 26 % 26)}{(char)('A' + n % 26)}";
        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId);
        var sucursal = Sucursal.Crear(
            restauranteId,
            slug,
            new DatosSucursal(slug, "Calle 1", "+525511111111", $"+5255{n:D8}", null, prefijo, ZonasHorarias.PorDefecto),
            Ahora);
        var repo = new SucursalRepository(ctx);
        repo.Agregar(sucursal, HorarioDia.SemanaCerrada(restauranteId, sucursal.Id));
        await repo.GuardarCambiosAsync(CancellationToken.None);
        return sucursal.Id;
    }

    private static LineaValidada Linea(decimal precio, int cantidad, params OpcionOfrecida[] opciones) =>
        new(new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Tacos al pastor", "Orden", false, precio, []),
            opciones, cantidad, precio + opciones.Sum(o => o.PrecioExtra));

    private static Pedido NuevoPedido(
        Guid restauranteId, Guid sucursalId, int numero, DateOnly fecha, Guid? clave = null, LineaValidada? linea = null) =>
        Pedido.Crear(restauranteId, sucursalId, numero, fecha, CanalPedido.Web, "José Ñúñez", "+525512345678",
            [linea ?? Linea(130m, 2)], clave ?? Guid.NewGuid(), Ahora);

    private static PedidoRepository Repo(RestauranteDbContext ctx) => new(ctx);

    private static Task<int> NumeroAsync(string cadena, Guid restauranteId, Guid sucursalId, DateOnly fecha) =>
        NumeroConAsync(PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId), sucursalId, fecha);

    private static async Task<int> NumeroConAsync(RestauranteDbContext ctx, Guid sucursalId, DateOnly fecha)
    {
        await using (ctx)
        {
            var repo = Repo(ctx);
            return await repo.EnTransaccionAsync(
                ct => repo.SiguienteNumeroAsync(sucursalId, fecha, ct), CancellationToken.None);
        }
    }

    [Fact(DisplayName = "015/RF-06: los números son consecutivos por sucursal y día y empiezan en 1")]
    public async Task Numeros_consecutivos_por_sucursal_y_dia()
    {
        var cadena = await BaseMigradaAsync();
        var restauranteId = await PostgresFixture.SembrarRestauranteAsync(cadena, "rf06");
        var a = await SembrarSucursalAsync(cadena, restauranteId, "sucursal-a");
        var b = await SembrarSucursalAsync(cadena, restauranteId, "sucursal-b");
        var manana = Hoy.AddDays(1);

        Assert.Equal(1, await NumeroAsync(cadena, restauranteId, a, Hoy));
        Assert.Equal(2, await NumeroAsync(cadena, restauranteId, a, Hoy));
        Assert.Equal(1, await NumeroAsync(cadena, restauranteId, a, manana));
        Assert.Equal(1, await NumeroAsync(cadena, restauranteId, b, Hoy));
        Assert.Equal(3, await NumeroAsync(cadena, restauranteId, a, Hoy));
        Assert.Equal(2, await NumeroAsync(cadena, restauranteId, b, Hoy));
    }

    [Fact(DisplayName = "015/RF-06: diez registros simultáneos no repiten número")]
    public async Task Diez_simultaneos_no_repiten_numero()
    {
        var cadena = await BaseMigradaAsync();
        var restauranteId = await PostgresFixture.SembrarRestauranteAsync(cadena, "rf06c");
        var sucursalId = await SembrarSucursalAsync(cadena, restauranteId, "centro");

        // Diez contextos, cada uno con su propia conexión.
        var numeros = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Task.Run(async () =>
        {
            await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId);
            var repo = Repo(ctx);
            return await repo.EnTransaccionAsync(async ct =>
            {
                var numero = await repo.SiguienteNumeroAsync(sucursalId, Hoy, ct);
                repo.Agregar(NuevoPedido(restauranteId, sucursalId, numero, Hoy));
                await repo.GuardarCambiosAsync(ct);
                return numero;
            }, CancellationToken.None);
        })));

        Assert.Equal(Enumerable.Range(1, 10), numeros.OrderBy(n => n));
        await using var lectura = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId);
        Assert.Equal(10, await lectura.Set<Pedido>().CountAsync());
    }

    [Fact(DisplayName = "015/RF-07: la misma clave de idempotencia no crea otro pedido")]
    public async Task Misma_clave_no_crea_otro_pedido()
    {
        var cadena = await BaseMigradaAsync();
        var restauranteId = await PostgresFixture.SembrarRestauranteAsync(cadena, "rf07");
        var sucursalId = await SembrarSucursalAsync(cadena, restauranteId, "centro");
        var otra = await SembrarSucursalAsync(cadena, restauranteId, "otra");
        var clave = Guid.NewGuid();

        await using (var ctx = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId))
        {
            var repo = Repo(ctx);
            repo.Agregar(NuevoPedido(restauranteId, sucursalId, 1, Hoy, clave));
            await repo.GuardarCambiosAsync(CancellationToken.None);
        }

        await using (var ctx = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId))
        {
            var repo = Repo(ctx);
            repo.Agregar(NuevoPedido(restauranteId, sucursalId, 2, Hoy, clave));
            await Assert.ThrowsAsync<PedidoDuplicadoException>(() => repo.GuardarCambiosAsync(CancellationToken.None));
        }

        // La misma clave en otra sucursal es otro pedido.
        await using (var ctx = PostgresFixture.CrearContexto(cadena, restauranteId, otra))
        {
            var repo = Repo(ctx);
            repo.Agregar(NuevoPedido(restauranteId, otra, 1, Hoy, clave));
            await repo.GuardarCambiosAsync(CancellationToken.None);
        }

        await using var lectura = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId);
        var existente = await Repo(lectura).ObtenerPorClaveAsync(sucursalId, clave, CancellationToken.None);
        Assert.NotNull(existente);
        Assert.Equal(1, existente.Numero);
        Assert.Equal(1, await lectura.Set<Pedido>().CountAsync());
    }

    [Fact(DisplayName = "015/RF-09: pedido, líneas, opciones y consentimiento se guardan juntos")]
    public async Task Pedido_lineas_opciones_y_consentimiento_se_guardan_juntos()
    {
        var cadena = await BaseMigradaAsync();
        var restauranteId = await PostgresFixture.SembrarRestauranteAsync(cadena, "rf09");
        var sucursalId = await SembrarSucursalAsync(cadena, restauranteId, "centro");
        var opcion = new OpcionOfrecida(Guid.NewGuid(), "Extras", "Queso", 12.35m);
        var pedido = NuevoPedido(restauranteId, sucursalId, 1, Hoy, linea: Linea(130.10m, 3, opcion));
        var consentimiento = Consentimiento.Crear(
            restauranteId, sucursalId, pedido.Id, "+525512345678", "2026-01", CanalPedido.Web, Ahora);

        await using (var ctx = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId))
        {
            var repo = Repo(ctx);
            repo.Agregar(pedido);
            new ConsentimientoRepository(ctx).Agregar(consentimiento);
            await repo.GuardarCambiosAsync(CancellationToken.None);
        }

        await using var nuevo = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId);
        var leido = await Repo(nuevo).ObtenerPorClaveAsync(sucursalId, pedido.ClaveIdempotencia, CancellationToken.None);
        Assert.NotNull(leido);
        Assert.Equal(pedido.Id, leido.Id);
        Assert.Equal("José Ñúñez", leido.NombreCliente);
        Assert.Equal("+525512345678", leido.TelefonoCliente);
        Assert.Equal(EstadoPedido.PendienteConfirmacion, leido.Estado);
        Assert.Equal(CanalPedido.Web, leido.Canal);
        Assert.Equal(Hoy, leido.FechaLocal);
        Assert.Equal(3 * (130.10m + 12.35m), leido.Total);
        var linea = Assert.Single(leido.Lineas);
        Assert.Equal(1, linea.Orden);
        Assert.Equal(142.45m, linea.PrecioUnitario);
        Assert.Equal(3, linea.Cantidad);
        Assert.Equal(427.35m, linea.Subtotal);
        Assert.Equal("Tacos al pastor", linea.NombrePlatillo);
        var guardada = Assert.Single(linea.Opciones);
        Assert.Equal((opcion.Id, "Extras", "Queso", 12.35m),
            (guardada.OpcionId, guardada.NombreGrupo, guardada.NombreOpcion, guardada.PrecioExtra));

        var guardado = await nuevo.Set<Consentimiento>().SingleAsync();
        Assert.Equal(pedido.Id, guardado.PedidoId);
        Assert.Equal("2026-01", guardado.VersionAviso);

        await using var conexion = new NpgsqlConnection(cadena);
        await conexion.OpenAsync();
        await using var cmd = conexion.CreateCommand();
        cmd.CommandText = "SELECT total::text FROM pedidos";
        Assert.Equal("427.35", (string?)await cmd.ExecuteScalarAsync());
    }

    [Fact(DisplayName = "015/RNF-01: los pedidos de otro restaurante no se ven")]
    public async Task Pedidos_de_otro_restaurante_no_se_ven()
    {
        var cadena = await BaseMigradaAsync();
        var restauranteA = await PostgresFixture.SembrarRestauranteAsync(cadena, "rnf01a");
        var restauranteB = await PostgresFixture.SembrarRestauranteAsync(cadena, "rnf01b");
        var sucursalA = await SembrarSucursalAsync(cadena, restauranteA, "centro");
        var sucursalB = await SembrarSucursalAsync(cadena, restauranteB, "centro");
        var pedido = NuevoPedido(restauranteA, sucursalA, 1, Hoy);
        await using (var ctx = PostgresFixture.CrearContexto(cadena, restauranteA, sucursalA))
        {
            var repo = Repo(ctx);
            repo.Agregar(pedido);
            new ConsentimientoRepository(ctx).Agregar(Consentimiento.Crear(
                restauranteA, sucursalA, pedido.Id, "+525512345678", "2026-01", CanalPedido.Web, Ahora));
            await repo.GuardarCambiosAsync(CancellationToken.None);
        }

        await using var ajeno = PostgresFixture.CrearContexto(cadena, restauranteB, sucursalB);
        Assert.Null(await Repo(ajeno).ObtenerPorClaveAsync(sucursalA, pedido.ClaveIdempotencia, CancellationToken.None));
        Assert.Null(await Repo(ajeno).ObtenerPorClaveAsync(sucursalB, pedido.ClaveIdempotencia, CancellationToken.None));
        Assert.Empty(await ajeno.Set<Pedido>().ToListAsync());
        Assert.Empty(await ajeno.Set<Consentimiento>().ToListAsync());

        await using var propio = PostgresFixture.CrearContexto(cadena, restauranteA, sucursalA);
        Assert.NotNull(await Repo(propio).ObtenerPorClaveAsync(sucursalA, pedido.ClaveIdempotencia, CancellationToken.None));
    }

    [Fact(DisplayName = "015/RF-07: el duplicado dentro de la transacción sale sin envolver y deja el contexto limpio")]
    public async Task Duplicado_dentro_de_la_transaccion_sale_sin_envolver_y_deja_contexto_limpio()
    {
        var cadena = await BaseMigradaAsync();
        var restauranteId = await PostgresFixture.SembrarRestauranteAsync(cadena, "rf07t");
        var sucursalId = await SembrarSucursalAsync(cadena, restauranteId, "centro");
        var clave = Guid.NewGuid();

        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId);
        var repo = Repo(ctx);
        await repo.EnTransaccionAsync(async ct =>
        {
            repo.Agregar(NuevoPedido(restauranteId, sucursalId, await repo.SiguienteNumeroAsync(sucursalId, Hoy, ct), Hoy, clave));
            await repo.GuardarCambiosAsync(ct);
            return 0;
        }, CancellationToken.None);

        await Assert.ThrowsAsync<PedidoDuplicadoException>(() => repo.EnTransaccionAsync(async ct =>
        {
            repo.Agregar(NuevoPedido(restauranteId, sucursalId, await repo.SiguienteNumeroAsync(sucursalId, Hoy, ct), Hoy, clave));
            await repo.GuardarCambiosAsync(ct);
            return 0;
        }, CancellationToken.None));

        Assert.DoesNotContain(ctx.ChangeTracker.Entries(), e => e.State == EntityState.Added);
        var original = await repo.ObtenerPorClaveAsync(sucursalId, clave, CancellationToken.None);
        Assert.NotNull(original);
        Assert.Equal(1, original.Numero);
        Assert.Equal(1, await ctx.Pedidos.CountAsync());
    }

    [Fact(DisplayName = "015/RF-07: un reintento por fallo transitorio no duplica el pedido")]
    public async Task Reintento_por_fallo_transitorio_no_duplica_el_pedido()
    {
        var cadena = await BaseMigradaAsync();
        var restauranteId = await PostgresFixture.SembrarRestauranteAsync(cadena, "rf07r");
        var sucursalId = await SembrarSucursalAsync(cadena, restauranteId, "centro");
        var clave = Guid.NewGuid();

        // Contexto con la misma estrategia de reintento que la DI de producción.
        var opciones = new DbContextOptionsBuilder<RestauranteDbContext>()
            .UseNpgsql(cadena, n => n.EnableRetryOnFailure(3, TimeSpan.FromMilliseconds(50), null)).Options;
        await using var ctx = new RestauranteDbContext(
            opciones, new ContextoRestauranteFijo(restauranteId), new ContextoSucursalFijo(sucursalId));
        var repo = Repo(ctx);
        var intentos = 0;

        await repo.EnTransaccionAsync(async ct =>
        {
            intentos++;
            var numero = await repo.SiguienteNumeroAsync(sucursalId, Hoy, ct);
            repo.Agregar(NuevoPedido(restauranteId, sucursalId, numero, Hoy, clave));
            if (intentos == 1)
            {
                throw new NpgsqlException("fallo transitorio simulado", new TimeoutException());
            }

            await repo.GuardarCambiosAsync(ct);
            return numero;
        }, CancellationToken.None);

        Assert.Equal(2, intentos);
        await using var lectura = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId);
        Assert.Equal(1, await lectura.Pedidos.CountAsync());
    }
}
