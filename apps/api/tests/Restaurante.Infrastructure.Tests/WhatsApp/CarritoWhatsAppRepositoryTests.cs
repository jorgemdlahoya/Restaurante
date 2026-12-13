using Microsoft.EntityFrameworkCore;
using Restaurante.Domain.WhatsApp;
using Restaurante.Infrastructure.Persistencia;
using Restaurante.Infrastructure.Tests.Persistencia;

namespace Restaurante.Infrastructure.Tests.WhatsApp;

/// <summary>Persistencia del carrito de WhatsApp y de la espera de cantidad (024).</summary>
[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class CarritoWhatsAppRepositoryTests(PostgresFixture postgres)
{
    private const string Cliente = "+525512345678";
    private static readonly DateTimeOffset Ahora = SemillaVerificacion.Ahora;
    private static readonly CancellationToken Ct = CancellationToken.None;

    private static async Task GuardarAsync(string cadena, Guid r, Guid s, CarritoWhatsApp carrito)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var repo = new CarritoWhatsAppRepository(ctx);
        repo.Agregar(carrito);
        await repo.GuardarCambiosAsync(Ct);
    }

    [Fact(DisplayName = "024/RF-17: BorrarCaducadosAsync borra sin contexto los carritos de cualquier sucursal con último cambio anterior al límite, con sus líneas, y conserva los vigentes")]
    public async Task Borra_caducados_sin_contexto_y_conserva_vigentes()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r1, s1) = await SemillaVerificacion.SembrarAsync(cadena, "car-rf17a");
        var (r2, s2) = await SemillaVerificacion.SembrarAsync(cadena, "car-rf17b");
        var limite = Ahora;

        var viejo1 = CarritoWhatsApp.Crear(r1, s1, Cliente, limite.AddHours(-3));
        viejo1.Agregar(Guid.NewGuid(), 1, "m1", limite.AddHours(-3));
        var viejo2 = CarritoWhatsApp.Crear(r2, s2, Cliente, limite.AddMinutes(-1));
        viejo2.Agregar(Guid.NewGuid(), 2, "m2", limite.AddMinutes(-1));
        var vigente = CarritoWhatsApp.Crear(r2, s2, "+525587654321", limite);
        vigente.Agregar(Guid.NewGuid(), 3, "m3", limite);
        await GuardarAsync(cadena, r1, s1, viejo1);
        await GuardarAsync(cadena, r2, s2, viejo2);
        await GuardarAsync(cadena, r2, s2, vigente);

        await using (var sinContexto = PostgresFixture.CrearContexto(cadena))
        {
            Assert.Equal(2, await new CarritoWhatsAppRepository(sinContexto).BorrarCaducadosAsync(limite, Ct));
        }

        await using var lectura = PostgresFixture.CrearContexto(cadena);
        var carritos = await lectura.CarritosWhatsApp.IgnoreQueryFilters().ToListAsync(Ct);
        Assert.Equal([vigente.Id], carritos.Select(c => c.Id));
        Assert.Equal(1, await lectura.Set<LineaCarritoWhatsApp>().CountAsync(Ct));
    }

    [Fact(DisplayName = "026/RF-15 (integración): una línea con opcion_ids se guarda y se relee con sus opciones en orden")]
    public async Task Linea_con_opciones_se_relee_en_orden()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "car-026rf15");
        var variante = Guid.NewGuid();
        var opciones = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        var carrito = CarritoWhatsApp.Crear(r, s, Cliente, Ahora);
        carrito.Agregar(variante, opciones, 2, "m1", Ahora);
        carrito.Agregar(variante, 1, "m2", Ahora);
        await GuardarAsync(cadena, r, s, carrito);

        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var leido = await new CarritoWhatsAppRepository(ctx).ObtenerAsync(Cliente, Ct);

        Assert.NotNull(leido);
        Assert.Equal(2, leido.Lineas.Count);
        Assert.Equal(opciones, leido.Lineas.Single(l => l.Cantidad == 2).OpcionIds);
        Assert.Empty(leido.Lineas.Single(l => l.Cantidad == 1).OpcionIds);
    }

    [Fact(DisplayName = "024/RF-16: ObtenerAsync en la sucursal B no ve el carrito del mismo teléfono en la sucursal A")]
    public async Task Obtener_no_ve_el_carrito_de_otra_sucursal()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, sA) = await SemillaVerificacion.SembrarAsync(cadena, "car-rf16");
        var sB = await SemillaVerificacion.SembrarSucursalAsync(cadena, r, "sur");
        var carrito = CarritoWhatsApp.Crear(r, sA, Cliente, Ahora);
        carrito.Agregar(Guid.NewGuid(), 1, "m1", Ahora);
        await GuardarAsync(cadena, r, sA, carrito);

        await using (var ctxB = PostgresFixture.CrearContexto(cadena, r, sB))
        {
            Assert.Null(await new CarritoWhatsAppRepository(ctxB).ObtenerAsync(Cliente, Ct));
        }

        await using var ctxA = PostgresFixture.CrearContexto(cadena, r, sA);
        var leido = await new CarritoWhatsAppRepository(ctxA).ObtenerAsync(Cliente, Ct);
        Assert.NotNull(leido);
        Assert.Single(leido.Lineas);
    }

    [Fact(DisplayName = "024/RF-20: Quitar borra el carrito y sus líneas en cascada")]
    public async Task Quitar_borra_en_cascada()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "car-rf20");
        var carrito = CarritoWhatsApp.Crear(r, s, Cliente, Ahora);
        carrito.Agregar(Guid.NewGuid(), 1, "m1", Ahora);
        carrito.Agregar(Guid.NewGuid(), 2, "m2", Ahora);
        await GuardarAsync(cadena, r, s, carrito);

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s))
        {
            var repo = new CarritoWhatsAppRepository(ctx);
            var existente = await repo.ObtenerAsync(Cliente, Ct);
            Assert.NotNull(existente);
            repo.Quitar(existente);
            await repo.GuardarCambiosAsync(Ct);
        }

        await using var lectura = PostgresFixture.CrearContexto(cadena, r, s);
        Assert.Null(await new CarritoWhatsAppRepository(lectura).ObtenerAsync(Cliente, Ct));
        Assert.Equal(0, await lectura.Set<LineaCarritoWhatsApp>().CountAsync(Ct));
    }

    [Fact(DisplayName = "024/RF-07: guardar y releer conserva líneas en orden, OpcionIds vacía y UltimoMensajeAplicado")]
    public async Task Guardar_y_releer_conserva_lineas_y_marca()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "car-rf07");
        var v1 = Guid.NewGuid();
        var v2 = Guid.NewGuid();
        var v3 = Guid.NewGuid();
        var carrito = CarritoWhatsApp.Crear(r, s, Cliente, Ahora);
        carrito.Agregar(v1, 2, "m1", Ahora);
        carrito.Agregar(v2, 5, "m2", Ahora);
        carrito.Agregar(v3, 99, "m3", Ahora.AddMinutes(1));
        await GuardarAsync(cadena, r, s, carrito);

        await using var lectura = PostgresFixture.CrearContexto(cadena, r, s);
        var leido = await new CarritoWhatsAppRepository(lectura).ObtenerAsync(Cliente, Ct);
        Assert.NotNull(leido);
        Assert.Equal("m3", leido.UltimoMensajeAplicado);
        Assert.Equal(Ahora.AddMinutes(1), leido.UltimoCambio);
        Assert.Equal([v1, v2, v3], leido.Lineas.Select(l => l.VarianteId));
        Assert.Equal([0, 1, 2], leido.Lineas.Select(l => l.Orden));
        Assert.Equal([2, 5, 99], leido.Lineas.Select(l => l.Cantidad));
        Assert.All(leido.Lineas, l => Assert.Empty(l.OpcionIds));
    }

    [Fact(DisplayName = "024/RF-05: la conversación guarda y relee VarianteEnEspera")]
    public async Task Conversacion_guarda_variante_en_espera()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "car-rf05");
        var variante = Guid.NewGuid();

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s))
        {
            var repo = new ConversacionWhatsAppRepository(ctx);
            var conversacion = ConversacionWhatsApp.Iniciar(r, s, Cliente, Ahora);
            conversacion.EsperarCantidad(variante);
            repo.Agregar(conversacion);
            await repo.GuardarCambiosAsync(Ct);
        }

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s))
        {
            var repo = new ConversacionWhatsAppRepository(ctx);
            var leida = await repo.ObtenerAsync(Cliente, Ct);
            Assert.NotNull(leida);
            Assert.Equal(variante, leida.VarianteEnEspera);
            leida.DejarDeEsperar();
            await repo.GuardarCambiosAsync(Ct);
        }

        await using var lectura = PostgresFixture.CrearContexto(cadena, r, s);
        var final = await new ConversacionWhatsAppRepository(lectura).ObtenerAsync(Cliente, Ct);
        Assert.Null(final!.VarianteEnEspera);
    }

    [Fact(DisplayName = "024/RNF-03: dos contextos que modifican el mismo carrito: el segundo guardado lanza DbUpdateConcurrencyException")]
    public async Task Dos_contextos_sobre_el_mismo_carrito_lanzan_concurrencia()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "car-rnf03");
        var carrito = CarritoWhatsApp.Crear(r, s, Cliente, Ahora);
        carrito.Agregar(Guid.NewGuid(), 1, "m1", Ahora);
        await GuardarAsync(cadena, r, s, carrito);

        await using var ctx1 = PostgresFixture.CrearContexto(cadena, r, s);
        await using var ctx2 = PostgresFixture.CrearContexto(cadena, r, s);
        var repo1 = new CarritoWhatsAppRepository(ctx1);
        var repo2 = new CarritoWhatsAppRepository(ctx2);
        var c1 = await repo1.ObtenerAsync(Cliente, Ct);
        var c2 = await repo2.ObtenerAsync(Cliente, Ct);
        Assert.NotNull(c1);
        Assert.NotNull(c2);

        c1.Agregar(Guid.NewGuid(), 1, "m2", Ahora.AddMinutes(1));
        c2.Agregar(Guid.NewGuid(), 1, "m3", Ahora.AddMinutes(1));
        await repo1.GuardarCambiosAsync(Ct);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => repo2.GuardarCambiosAsync(Ct));
    }
}
