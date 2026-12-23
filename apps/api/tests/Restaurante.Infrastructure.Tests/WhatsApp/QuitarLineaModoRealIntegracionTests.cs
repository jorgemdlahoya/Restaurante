using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
using Restaurante.Application.Features.WhatsApp.Bot;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.WhatsApp;
using Restaurante.Infrastructure.Persistencia;
using Restaurante.Infrastructure.Tests.Persistencia;
using Restaurante.Infrastructure.WhatsApp;

namespace Restaurante.Infrastructure.Tests.WhatsApp;

/// <summary>
/// «Quitar» desde el bot en modo real (031/RF-08) con EF Core y PostgreSQL reales y un solo contexto: el mensajero de la
/// Cloud API no guarda nada, así que el resumen relee el carrito con la línea quitada sólo en memoria.
/// </summary>
[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class QuitarLineaModoRealIntegracionTests(PostgresFixture postgres)
{
    private const string Cliente = "+525512345678";
    private static readonly DateTimeOffset Ahora = SemillaVerificacion.Ahora;
    private static readonly CancellationToken Ct = CancellationToken.None;

    [Theory(DisplayName = "031/RF-08: tras «Quitar», el resumen enviado sin guardar no incluye la línea y al guardar queda fuera de la base con el orden consecutivo")]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Quitar_sin_guardado_intermedio(int quitada)
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "quitar-real-" + quitada.ToString(CultureInfo.InvariantCulture));

        Guid s;
        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var sucursal = Sucursal.Crear(r, "centro",
                new DatosSucursal("Centro", "Calle 1", "+525511111111", "+525500001234", "109876543210", "C", ZonasHorarias.PorDefecto),
                Ahora);
            var repo = new SucursalRepository(ctx);
            repo.Agregar(sucursal, Enum.GetValues<DiaSemana>()
                .Select(d => HorarioDia.Crear(r, sucursal.Id, d, new TimeOnly(0, 0), new TimeOnly(23, 59)))
                .ToList());
            await repo.GuardarCambiosAsync(Ct);
            s = sucursal.Id;
        }

        string[] nombres = ["Tacos", "Agua", "Flan"];
        var variantes = new List<Variante>();
        var platillos = new List<Platillo>();
        var categoria = Categoria.Crear(r, new DatosCategoria("Antojitos", null, 1), Ahora);
        Guid[] lineas;
        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s))
        {
            ctx.Categorias.Add(categoria);
            var carrito = CarritoWhatsApp.Crear(r, s, Cliente, Ahora);
            for (var i = 0; i < nombres.Length; i++)
            {
                var platillo = Platillo.Crear(r, categoria.Id, new DatosPlatillo(nombres[i], null, null, i + 1, []), Ahora);
                var variante = Variante.Crear(r, platillo.Id, new DatosVariante("Regular", 10m * (i + 1), null), Ahora);
                platillos.Add(platillo);
                variantes.Add(variante);
                carrito.Agregar(variante.Id, 1, "m" + i.ToString(CultureInfo.InvariantCulture), Ahora);
            }

            ctx.Platillos.AddRange(platillos);
            ctx.Variantes.AddRange(variantes);
            ctx.CarritosWhatsApp.Add(carrito);
            await ctx.SaveChangesAsync(Ct);
            lineas = carrito.Lineas.OrderBy(l => l.Orden).Select(l => l.Id).ToArray();
        }

        var menu = new VistaMenuWhatsApp([new CategoriaWhatsApp(categoria.Id, categoria.Nombre, null,
            platillos.Select((p, i) => new PlatilloWhatsApp(p.Id, categoria.Id, p.Nombre, null, null, [],
                [new VarianteWhatsApp(variantes[i].Id, "Regular", variantes[i].Precio)])).ToList())]);
        var esperadas = variantes.Where((_, i) => i != quitada).Select(v => v.Id).ToList();
        var manejador = new ManejadorHttpFalso();
        var registro = new RegistroLogs<MensajeroWhatsAppCloud>();

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s))
        {
            var mensajero = new MensajeroCapturador(new MensajeroWhatsAppCloud(
                new SucursalRepository(ctx), new ClienteCloudApiWhatsApp(new HttpClient(manejador), "token-de-prueba"), registro));
            var carritos = new CarritoWhatsAppRepository(ctx);
            var reloj = new RelojFijo(Ahora);
            var constructor = new ConstructorMenuOfrecido(
                new DisponibilidadRepository(ctx, new ContextoRestauranteFijo(r)),
                new GrupoModificadoresRepository(ctx),
                new OpcionModificadorRepository(ctx));
            var resumen = new ResumenCarritoWhatsApp(new PlatilloRepository(ctx), new VarianteRepository(ctx), constructor);
            var bot = new BotCarritoWhatsApp(
                carritos, resumen, mensajero, reloj, new BotOpcionesWhatsApp(constructor, mensajero), constructor);
            var edicion = new BotEdicionCarritoWhatsApp(carritos, resumen, bot, mensajero, reloj);
            var mensaje = MensajeEntranteWhatsApp.Crear(
                r, s, "wamid.quitar", Cliente, Ahora, TipoMensajeEntrante.RespuestaBoton, null, "x", Ahora);

            await edicion.QuitarAsync(mensaje, menu, lineas[quitada], Ct);

            // Todo se envió por la Cloud API sin fallos y antes de guardar.
            Assert.Empty(registro.Entradas);
            Assert.Equal(mensajero.Enviados.Count, manejador.Peticiones);
            Assert.Equal(3, mensajero.Enviados.Count);
            var textos = mensajero.Enviados.OfType<MensajeSalienteWhatsApp.Texto>().Select(t => t.Cuerpo).ToList();
            var cuerpoResumen = textos[1];
            Assert.DoesNotContain(nombres[quitada], cuerpoResumen, StringComparison.Ordinal);
            foreach (var nombre in nombres.Where((_, i) => i != quitada))
            {
                Assert.Contains(nombre, cuerpoResumen, StringComparison.Ordinal);
            }

            await carritos.GuardarCambiosAsync(Ct);
        }

        await using var lectura = PostgresFixture.CrearContexto(cadena, r, s);
        var guardado = await new CarritoWhatsAppRepository(lectura).ObtenerAsync(Cliente, Ct);
        Assert.NotNull(guardado);
        Assert.Equal(esperadas, guardado.Lineas.OrderBy(l => l.Orden).Select(l => l.VarianteId));
        Assert.Equal([0, 1], guardado.Lineas.OrderBy(l => l.Orden).Select(l => l.Orden));
    }

    /// <summary>Anota cada mensaje y lo entrega al mensajero real, que no guarda nada.</summary>
    private sealed class MensajeroCapturador(IMensajeroWhatsApp real) : IMensajeroWhatsApp
    {
        public List<MensajeSalienteWhatsApp> Enviados { get; } = [];

        public Task EnviarAsync(
            Guid restauranteId, Guid sucursalId, string telefono, MensajeSalienteWhatsApp mensaje, CancellationToken ct)
        {
            Enviados.Add(mensaje);
            return real.EnviarAsync(restauranteId, sucursalId, telefono, mensaje, ct);
        }
    }

    private sealed class RelojFijo(DateTimeOffset ahora) : IReloj
    {
        public DateTimeOffset Ahora => ahora;
    }
}
