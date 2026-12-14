using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Impresion;
using Restaurante.Application.Features.Pedidos;
using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
using Restaurante.Application.Features.WhatsApp.Bot;
using Restaurante.Application.Features.WhatsApp.Cierre;
using Restaurante.Domain.Impresion;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Privacidad;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.WhatsApp;
using Restaurante.Infrastructure.Persistencia;
using Restaurante.Infrastructure.Tests.Persistencia;

namespace Restaurante.Infrastructure.Tests.WhatsApp;

/// <summary>
/// El cierre por WhatsApp (<see cref="CerrarPedidoWhatsAppHandler"/>) con EF Core y PostgreSQL reales y un solo contexto
/// compartido, como en el bot (025/RF-07, RF-13, RNF-03): transacción, xmin del carrito y borrado en cascada de sus líneas.
/// </summary>
[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class CierrePedidoWhatsAppIntegracionTests(PostgresFixture postgres)
{
    private const string Cliente = "+525512345678";
    private const string Nombre = "Ana López";
    private static readonly DateTimeOffset Ahora = SemillaVerificacion.Ahora;
    private static readonly CancellationToken Ct = CancellationToken.None;

    private sealed record Escenario(string Cadena, Guid R, Guid S, Guid Tacos, Guid Agua, Guid CarritoId);

    /// <summary>
    /// Base migrada con una sucursal abierta todo el día, un menú (tacos $130, agua $30), una impresora de mostrador y
    /// cocina, la baja de avisos del cliente y su carrito (2 tacos, 1 agua) con el resumen mostrado (versión 1).
    /// </summary>
    private async Task<Escenario> SembrarAsync(string slug, bool aguaDisponible = true)
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, slug);

        Guid s;
        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var sucursal = Sucursal.Crear(r, "centro",
                new DatosSucursal("Centro", "Calle 1", "+525511111111", "+525500001234", null, "C", ZonasHorarias.PorDefecto),
                Ahora);
            var repo = new SucursalRepository(ctx);
            repo.Agregar(sucursal, Enum.GetValues<DiaSemana>()
                .Select(d => HorarioDia.Crear(r, sucursal.Id, d, new TimeOnly(0, 0), new TimeOnly(23, 59)))
                .ToList());
            await repo.GuardarCambiosAsync(Ct);
            s = sucursal.Id;
        }

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s))
        {
            var categoria = Categoria.Crear(r, new DatosCategoria("Antojitos", null, 1), Ahora);
            var platilloTacos = Platillo.Crear(r, categoria.Id, new DatosPlatillo("Tacos", null, null, 1, []), Ahora);
            var platilloAgua = Platillo.Crear(r, categoria.Id, new DatosPlatillo("Agua", null, null, 2, []), Ahora);
            var tacos = Variante.Crear(r, platilloTacos.Id, new DatosVariante("Regular", 130m, null), Ahora);
            var agua = Variante.Crear(r, platilloAgua.Id, new DatosVariante("Regular", 30m, null), Ahora);
            ctx.Categorias.Add(categoria);
            ctx.Platillos.AddRange(platilloTacos, platilloAgua);
            ctx.Variantes.AddRange(tacos, agua);
            ctx.DispositivosImpresion.Add(DispositivoImpresion.Crear(r, s, "Caja", AnchoPapel.Mm80,
                EstacionImpresion.Mostrador | EstacionImpresion.Cocina, new string('a', 64), Ahora));
            await new BajaAvisosRepository(ctx).DarDeBajaAsync(r, s, Cliente, Ahora, Ct);

            var carrito = CarritoWhatsApp.Crear(r, s, Cliente, Ahora);
            carrito.Agregar(tacos.Id, 2, "m1", Ahora);
            carrito.Agregar(agua.Id, 1, "m2", Ahora);
            carrito.MostrarResumen(Nombre, new Dictionary<Guid, decimal>
            {
                [carrito.Lineas.Single(l => l.VarianteId == tacos.Id).Id] = 130m,
                [carrito.Lineas.Single(l => l.VarianteId == agua.Id).Id] = 30m,
            });
            ctx.CarritosWhatsApp.Add(carrito);
            await ctx.SaveChangesAsync(Ct);

            if (!aguaDisponible)
            {
                // El agua sale del menú después de mostrar el resumen.
                platilloAgua.Desactivar();
                await ctx.SaveChangesAsync(Ct);
            }

            return new Escenario(cadena, r, s, tacos.Id, agua.Id, carrito.Id);
        }
    }

    private static CerrarPedidoWhatsAppHandler Handler(
        RestauranteDbContext ctx, Escenario e, IBajaAvisosRepository? bajas = null)
    {
        var reloj = new RelojFijo(Ahora);
        var sucursales = new SucursalRepository(ctx);
        return new CerrarPedidoWhatsAppHandler(
            new ContextoSucursalFijo(e.S),
            sucursales,
            new AtencionWhatsApp(sucursales, new CierreTemporalRepository(ctx)),
            new AvisoFijo(),
            new ConstructorMenuOfrecido(
                new DisponibilidadRepository(ctx, new ContextoRestauranteFijo(e.R)),
                new GrupoModificadoresRepository(ctx),
                new OpcionModificadorRepository(ctx)),
            new PedidoRepository(ctx),
            new ConsentimientoRepository(ctx),
            new CreadorTrabajosImpresion(new DispositivoImpresionRepository(ctx), new TrabajoImpresionRepository(ctx), reloj),
            bajas ?? new BajaAvisosRepository(ctx),
            new CarritoWhatsAppRepository(ctx),
            new AvisosPedidoConfirmado(new TableroNulo(), new ImpresionNula(), NullLogger<AvisosPedidoConfirmado>.Instance),
            reloj,
            NullLogger<CerrarPedidoWhatsAppHandler>.Instance);
    }

    private static CerrarPedidoWhatsAppCommand Comando(Escenario e) => new(Cliente, e.CarritoId, 1, "resto-a");

    private static async Task<long> ContarAsync(string cadena, string tabla)
    {
        await using var conexion = new NpgsqlConnection(cadena);
        await conexion.OpenAsync();
        await using var cmd = conexion.CreateCommand();
        cmd.CommandText = $"SELECT count(*) FROM {tabla}";
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    [Fact(DisplayName = "025/RF-07: con EF y PostgreSQL reales registra el pedido Confirmada/WhatsAppBot con su consentimiento y trabajos de impresión, quita la baja y borra el carrito con sus líneas")]
    public async Task Registra_el_pedido_y_borra_el_carrito()
    {
        var e = await SembrarAsync("cie-int-ok");

        ResultadoCierreWhatsApp resultado;
        await using (var ctx = PostgresFixture.CrearContexto(e.Cadena, e.R, e.S))
        {
            resultado = await Handler(ctx, e).Handle(Comando(e), Ct);
        }

        var registrado = Assert.IsType<ResultadoCierreWhatsApp.Registrado>(resultado);
        await using var lectura = PostgresFixture.CrearContexto(e.Cadena, e.R, e.S);
        var pedido = await new PedidoRepository(lectura).ObtenerPorClaveAsync(e.S, e.CarritoId, Ct);
        Assert.NotNull(pedido);
        Assert.Equal(registrado.Pedido.Id, pedido.Id);
        Assert.Equal(EstadoPedido.Confirmada, pedido.Estado);
        Assert.Equal(CanalPedido.WhatsAppBot, pedido.Canal);
        Assert.Equal(1, pedido.Numero);
        Assert.Equal(Nombre, pedido.NombreCliente);
        Assert.Equal(290m, pedido.Total);
        Assert.Equal([(e.Tacos, 2), (e.Agua, 1)], pedido.Lineas.OrderBy(l => l.Orden).Select(l => (l.VarianteId, l.Cantidad)));

        var consentimiento = await lectura.Consentimientos.AsNoTracking().SingleAsync();
        Assert.Equal(pedido.Id, consentimiento.PedidoId);
        Assert.Equal(CanalPedido.WhatsAppBot, consentimiento.Canal);
        Assert.Equal("2026-11-10", consentimiento.VersionAviso);
        Assert.Equal(
            [EstacionImpresion.Mostrador, EstacionImpresion.Cocina],
            await lectura.TrabajosImpresion.AsNoTracking().Where(t => t.PedidoId == pedido.Id)
                .OrderBy(t => t.Estacion).Select(t => t.Estacion).ToListAsync());
        Assert.False(await new BajaAvisosRepository(lectura).EstaDadoDeBajaAsync(e.S, Cliente, Ct));
        Assert.Equal(0, await ContarAsync(e.Cadena, "carritos_whatsapp"));
        Assert.Equal(0, await ContarAsync(e.Cadena, "lineas_carrito_whatsapp"));
    }

    [Fact(DisplayName = "025/RNF-03: un fallo dentro de la transacción no deja pedido, consentimiento, trabajos ni número consumido, y el carrito sigue con su resumen mostrado")]
    public async Task Un_fallo_en_la_transaccion_no_deja_nada()
    {
        var e = await SembrarAsync("cie-int-fallo");

        await using (var ctx = PostgresFixture.CrearContexto(e.Cadena, e.R, e.S))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => Handler(ctx, e, new BajasQueFallan()).Handle(Comando(e), Ct));
        }

        Assert.Equal(0, await ContarAsync(e.Cadena, "pedidos"));
        Assert.Equal(0, await ContarAsync(e.Cadena, "consentimientos"));
        Assert.Equal(0, await ContarAsync(e.Cadena, "trabajos_impresion"));
        Assert.Equal(0, await ContarAsync(e.Cadena, "secuencias_pedido"));
        await using var lectura = PostgresFixture.CrearContexto(e.Cadena, e.R, e.S);
        Assert.True(await new BajaAvisosRepository(lectura).EstaDadoDeBajaAsync(e.S, Cliente, Ct));
        var carrito = await new CarritoWhatsAppRepository(lectura).ObtenerAsync(Cliente, Ct);
        Assert.NotNull(carrito);
        Assert.Equal(e.CarritoId, carrito.Id);
        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, carrito.PasoCierre);
        Assert.Equal(1, carrito.VersionResumen);
        Assert.Equal([e.Tacos, e.Agua], carrito.Lineas.Select(l => l.VarianteId));
    }

    [Fact(DisplayName = "025/RF-13: con una línea que dejó de estar a la venta no registra nada; al guardar, la línea sale de la base y el resto del carrito queda")]
    public async Task Cambios_quita_la_linea_no_disponible()
    {
        var e = await SembrarAsync("cie-int-cambios", aguaDisponible: false);

        await using (var ctx = PostgresFixture.CrearContexto(e.Cadena, e.R, e.S))
        {
            var resultado = await Handler(ctx, e).Handle(Comando(e), Ct);

            var cambios = Assert.IsType<ResultadoCierreWhatsApp.Cambios>(resultado);
            Assert.Equal([new CambioCierre(e.Agua, true, null, null)], cambios.Lista);
            // El bot responde con este carrito, sin releerlo; lo guarda quien atiende el mensaje.
            Assert.Equal(e.CarritoId, cambios.Carrito.Id);
            Assert.Equal([e.Tacos], cambios.Carrito.Lineas.Select(l => l.VarianteId));
            await new CarritoWhatsAppRepository(ctx).GuardarCambiosAsync(Ct);
        }

        Assert.Equal(0, await ContarAsync(e.Cadena, "pedidos"));
        Assert.Equal(0, await ContarAsync(e.Cadena, "consentimientos"));
        Assert.Equal(1, await ContarAsync(e.Cadena, "lineas_carrito_whatsapp"));
        await using var lectura = PostgresFixture.CrearContexto(e.Cadena, e.R, e.S);
        var carrito = await new CarritoWhatsAppRepository(lectura).ObtenerAsync(Cliente, Ct);
        Assert.NotNull(carrito);
        Assert.Equal([e.Tacos], carrito.Lineas.Select(l => l.VarianteId));
        Assert.Equal(2, Assert.Single(carrito.Lineas).Cantidad);
    }

    [Fact(DisplayName = "025/RF-07: un fallo transitorio al confirmar la transacción se reintenta y registra un solo pedido, con número 1, y borra el carrito")]
    public async Task Un_fallo_transitorio_se_reintenta()
    {
        var e = await SembrarAsync("cie-int-reintento");
        var fallo = new FalloTransitorioAlConfirmar();
        var opciones = new DbContextOptionsBuilder<RestauranteDbContext>()
            .UseNpgsql(e.Cadena, n => n.EnableRetryOnFailure(3, TimeSpan.FromMilliseconds(50), null))
            .AddInterceptors(fallo)
            .Options;

        ResultadoCierreWhatsApp resultado;
        await using (var ctx = new RestauranteDbContext(opciones, new ContextoRestauranteFijo(e.R), new ContextoSucursalFijo(e.S)))
        {
            resultado = await Handler(ctx, e).Handle(Comando(e), Ct);
        }

        Assert.True(fallo.Fallo);
        var pedido = Assert.IsType<ResultadoCierreWhatsApp.Registrado>(resultado).Pedido;
        Assert.Equal(1, pedido.Numero);
        Assert.Equal(1, await ContarAsync(e.Cadena, "pedidos"));
        Assert.Equal(1, await ContarAsync(e.Cadena, "consentimientos"));
        Assert.Equal(0, await ContarAsync(e.Cadena, "carritos_whatsapp"));
        Assert.Equal(0, await ContarAsync(e.Cadena, "lineas_carrito_whatsapp"));
    }

    /// <summary>Falla una vez, transitoriamente, al confirmar la primera transacción.</summary>
    private sealed class FalloTransitorioAlConfirmar : DbTransactionInterceptor
    {
        public bool Fallo { get; private set; }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction, TransactionEventData eventData, InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            if (!Fallo)
            {
                Fallo = true;
                throw new NpgsqlException("Fallo transitorio simulado", new TimeoutException());
            }

            return base.TransactionCommittingAsync(transaction, eventData, result, cancellationToken);
        }
    }

    private sealed class BajasQueFallan : IBajaAvisosRepository
    {
        public Task<bool> EstaDadoDeBajaAsync(Guid sucursalId, string telefono, CancellationToken ct) => Task.FromResult(false);

        public Task DarDeBajaAsync(Guid restauranteId, Guid sucursalId, string telefono, DateTimeOffset ahora, CancellationToken ct) =>
            Task.CompletedTask;

        public Task QuitarAsync(Guid sucursalId, string telefono, CancellationToken ct) =>
            throw new InvalidOperationException("Fallo simulado dentro de la transacción");
    }

    private sealed class AvisoFijo : IProveedorAvisoPrivacidad
    {
        public Task<AvisoPrivacidad?> ObtenerAsync(string slugRestaurante, CancellationToken ct) =>
            Task.FromResult<AvisoPrivacidad?>(new AvisoPrivacidad("2026-11-10", null, null, null, null, null, null));
    }

    private sealed class RelojFijo(DateTimeOffset ahora) : IReloj
    {
        public DateTimeOffset Ahora => ahora;
    }

    private sealed class TableroNulo : INotificadorTablero
    {
        public Task PedidoCambioAsync(Guid restauranteId, Guid sucursalId, Guid pedidoId, TipoCambioTablero tipo, CancellationToken ct) =>
            Task.CompletedTask;
    }

    private sealed class ImpresionNula : INotificadorImpresion
    {
        public Task NuevoPedidoGuardadoAsync(Guid restauranteId, Guid sucursalId, Guid pedidoId, CancellationToken ct) =>
            Task.CompletedTask;
    }
}
