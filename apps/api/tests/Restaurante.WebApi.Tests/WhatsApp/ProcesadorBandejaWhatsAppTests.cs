using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.WhatsApp;
using Restaurante.WebApi.Servicios;
using Restaurante.WebApi.Tests.Infraestructura;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.WebApi.Tests.WhatsApp;

/// <summary>Proceso en segundo plano de la bandeja de entrada de WhatsApp y purga del buzón (023/RF-07, RF-26).</summary>
[Collection(ColeccionApi.Nombre)]
public sealed class ProcesadorBandejaWhatsAppTests : IDisposable
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 12, 18, 0, 0, TimeSpan.Zero);
    private const string ClienteA = "+525511112222";
    private const string ClienteB = "+525533334444";
    private const string TextoBaja =
        "Listo, ya no te enviaremos avisos de esta sucursal. Si vuelves a escribirnos para hacer un pedido, los reactivaremos.";

    private readonly RelojFijo _reloj = new(Ahora);
    private readonly TiempoPrueba _tiempo = new(Ahora);
    private readonly LogCapturado _log = new();
    private readonly FabricaApi _fabrica;
    private readonly RestauranteEntidad _restaurante;
    private readonly Sucursal _sucursal;
    private readonly ProcesadorBandejaWhatsApp _procesador;

    public ProcesadorBandejaWhatsAppTests()
    {
        _fabrica = new FabricaApi
        {
            AjustarServicios = servicios =>
            {
                servicios.RemoveAll<IReloj>();
                servicios.AddSingleton<IReloj>(_reloj);
            },
        };
        _restaurante = _fabrica.SembrarRestaurante("Resto A", "resto-a");
        _sucursal = _fabrica.SembrarSucursal(_restaurante.Id, "centro", "Centro");
        _procesador = new ProcesadorBandejaWhatsApp(
            _fabrica.Services.GetRequiredService<IServiceScopeFactory>(), _tiempo, _log);
    }

    public void Dispose() => _fabrica.Dispose();

    private AlmacenWhatsApp Almacen => _fabrica.WhatsAppAlmacen;

    private MensajeEntranteWhatsApp Entrante(string id, string telefono, string texto, TimeSpan envio)
    {
        var mensaje = MensajeEntranteWhatsApp.Crear(
            _restaurante.Id, _sucursal.Id, id, telefono, Ahora + envio, TipoMensajeEntrante.Texto, texto, null, Ahora);
        Almacen.Bandeja.Add(mensaje);
        return mensaje;
    }

    private static string Cuerpo(MensajeBuzonWhatsApp mensaje) =>
        JsonDocument.Parse(mensaje.Contenido).RootElement.GetProperty("text").GetProperty("body").GetString()!;

    [Fact(DisplayName = "023/RF-07: la API no arranca el proceso de la bandeja en las pruebas y lo registra cada 2 segundos")]
    public void La_api_registra_el_servicio_y_la_fabrica_lo_quita()
    {
        Assert.DoesNotContain(_fabrica.Services.GetServices<IHostedService>(), s => s is ServicioBandejaWhatsApp);

        var servicios = new ServiceCollection()
            .AddWebApiServices(FabricaApi.ClaveJwt, ["http://localhost:5173"]);
        Assert.Contains(servicios, d =>
            d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(ServicioBandejaWhatsApp));
        Assert.Equal(TimeSpan.FromSeconds(2), ServicioBandejaWhatsApp.Periodo);
        Assert.Equal(50, ProcesadorBandejaWhatsApp.TamanoLote);
    }

    [Fact(DisplayName = "023/RF-07: dos mensajes del mismo cliente con timestamps invertidos en el lote se atienden por fecha")]
    public async Task Mensajes_con_timestamps_invertidos_se_atienden_por_fecha()
    {
        // El JSON los trae al revés: el posterior ("hola") se guardó antes que el anterior ("baja").
        var posterior = Entrante("wamid.2", ClienteA, "hola", TimeSpan.FromSeconds(5));
        var anterior = Entrante("wamid.1", ClienteA, "baja", TimeSpan.Zero);

        var procesados = await _procesador.ProcesarVueltaAsync(CancellationToken.None);

        Assert.Equal(2, procesados);
        Assert.Equal(EstadoMensajeEntrante.Procesado, anterior.Estado);
        Assert.Equal(EstadoMensajeEntrante.Procesado, posterior.Estado);
        var buzon = Almacen.Buzon.Where(m => m.Telefono == ClienteA).ToList();
        Assert.True(buzon.Count >= 2);
        Assert.Equal(TextoBaja, Cuerpo(buzon[0]));
        Assert.NotEqual(TextoBaja, Cuerpo(buzon[1]));
    }

    [Fact(DisplayName = "023/RF-07: si el primero falla, el segundo de esa conversación espera a la siguiente vuelta y otro cliente sí se atiende")]
    public async Task Si_el_primero_falla_el_segundo_de_la_conversacion_espera()
    {
        var a1 = Entrante("wamid.a1", ClienteA, "baja", TimeSpan.Zero);
        var a2 = Entrante("wamid.a2", ClienteA, "hola", TimeSpan.FromSeconds(5));
        var b1 = Entrante("wamid.b1", ClienteB, "baja", TimeSpan.Zero);
        Almacen.TelefonosQueFallan.Add(ClienteA);

        var primera = await _procesador.ProcesarVueltaAsync(CancellationToken.None);

        Assert.Equal(1, primera);
        Assert.Equal(EstadoMensajeEntrante.Procesado, b1.Estado);
        Assert.Equal(EstadoMensajeEntrante.Pendiente, a1.Estado);
        Assert.Equal(1, a1.Intentos);
        Assert.Equal(EstadoMensajeEntrante.Pendiente, a2.Estado);
        Assert.Equal(0, a2.Intentos);
        Assert.DoesNotContain(Almacen.Buzon, m => m.Telefono == ClienteA);

        Almacen.TelefonosQueFallan.Clear();
        var segunda = await _procesador.ProcesarVueltaAsync(CancellationToken.None);

        Assert.Equal(2, segunda);
        Assert.Equal(EstadoMensajeEntrante.Procesado, a1.Estado);
        Assert.Equal(EstadoMensajeEntrante.Procesado, a2.Estado);
        Assert.Equal(TextoBaja, Cuerpo(Almacen.Buzon.First(m => m.Telefono == ClienteA)));
    }

    [Fact(DisplayName = "023/RF-07: tras 3 fallos el mensaje queda Fallido y el log tiene sólo su id y el tipo de excepción")]
    public async Task Tras_tres_fallos_queda_fallido_y_el_log_no_filtra_datos()
    {
        var mensaje = Entrante("wamid.f1", ClienteA, "baja", TimeSpan.Zero);
        Almacen.TelefonosQueFallan.Add(ClienteA);

        for (var vuelta = 1; vuelta <= MensajeEntranteWhatsApp.MaxIntentos; vuelta++)
        {
            Assert.Equal(0, await _procesador.ProcesarVueltaAsync(CancellationToken.None));
            Assert.Equal(vuelta, mensaje.Intentos);
        }

        Assert.Equal(EstadoMensajeEntrante.Fallido, mensaje.Estado);
        // Un mensaje Fallido ya no se reintenta.
        Assert.Equal(0, await _procesador.ProcesarVueltaAsync(CancellationToken.None));
        Assert.Equal(MensajeEntranteWhatsApp.MaxIntentos, mensaje.Intentos);

        var fallos = _log.Entradas.Where(e => e.Nivel >= LogLevel.Warning).ToList();
        Assert.Equal(3, fallos.Count);
        Assert.All(fallos, e =>
        {
            Assert.Contains(mensaje.Id.ToString(), e.Mensaje);
            Assert.Contains(nameof(InvalidOperationException), e.Mensaje);
        });
        foreach (var entrada in _log.Entradas)
        {
            Assert.Null(entrada.Excepcion);
            Assert.DoesNotContain("5511112222", entrada.Mensaje);
            Assert.DoesNotContain("Falla simulada", entrada.Mensaje);
            Assert.DoesNotContain("baja", entrada.Mensaje, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact(DisplayName = "023/RF-26: la purga borra lo de más de 24 h y no corre dos veces en el mismo minuto")]
    public async Task La_purga_borra_lo_viejo_y_corre_como_mucho_una_vez_por_minuto()
    {
        MensajeBuzonWhatsApp Buzon(TimeSpan antiguedad) => MensajeBuzonWhatsApp.Crear(
            _restaurante.Id, _sucursal.Id, ClienteA, "text", "{}", Ahora - antiguedad);
        var viejo = Buzon(TimeSpan.FromHours(24) + TimeSpan.FromSeconds(1));
        var limite = Buzon(TimeSpan.FromHours(24));
        var reciente = Buzon(TimeSpan.FromHours(1));
        Almacen.Buzon.AddRange([viejo, limite, reciente]);

        await _procesador.ProcesarVueltaAsync(CancellationToken.None);

        Assert.Equal(1, Almacen.Purgas);
        Assert.DoesNotContain(viejo, Almacen.Buzon);
        Assert.Contains(limite, Almacen.Buzon);
        Assert.Contains(reciente, Almacen.Buzon);

        // Treinta segundos después: no purga aunque haya algo vencido.
        var otroViejo = Buzon(TimeSpan.FromHours(30));
        Almacen.Buzon.Add(otroViejo);
        _tiempo.Avanzar(TimeSpan.FromSeconds(30));
        await _procesador.ProcesarVueltaAsync(CancellationToken.None);
        Assert.Equal(1, Almacen.Purgas);
        Assert.Contains(otroViejo, Almacen.Buzon);

        // Pasado el minuto vuelve a purgar.
        _tiempo.Avanzar(TimeSpan.FromSeconds(30));
        _reloj.Ahora = _tiempo.GetUtcNow();
        await _procesador.ProcesarVueltaAsync(CancellationToken.None);
        Assert.Equal(2, Almacen.Purgas);
        Assert.DoesNotContain(otroViejo, Almacen.Buzon);
    }

    [Fact(DisplayName = "024/RF-17: el procesador lanza la purga de carritos junto con la del buzón y no más de una vez por minuto")]
    public async Task La_purga_de_carritos_corre_junto_con_la_del_buzon_y_como_mucho_una_vez_por_minuto()
    {
        CarritoWhatsApp Carrito(string telefono, TimeSpan antiguedad)
        {
            var carrito = CarritoWhatsApp.Crear(_restaurante.Id, _sucursal.Id, telefono, Ahora - antiguedad);
            carrito.Agregar(Guid.NewGuid(), 1, "wamid." + telefono, Ahora - antiguedad);
            return carrito;
        }

        var viejo = Carrito(ClienteA, CarritoWhatsApp.Vigencia + TimeSpan.FromSeconds(1));
        var vigente = Carrito(ClienteB, TimeSpan.FromMinutes(30));
        Almacen.Carritos.AddRange([viejo, vigente]);

        await _procesador.ProcesarVueltaAsync(CancellationToken.None);

        Assert.Equal(1, Almacen.Purgas);
        Assert.DoesNotContain(viejo, Almacen.Carritos);
        Assert.Contains(vigente, Almacen.Carritos);

        // Treinta segundos después: no purga aunque haya un carrito caducado.
        var otroViejo = Carrito("+525544445555", TimeSpan.FromHours(5));
        Almacen.Carritos.Add(otroViejo);
        _tiempo.Avanzar(TimeSpan.FromSeconds(30));
        await _procesador.ProcesarVueltaAsync(CancellationToken.None);
        Assert.Equal(1, Almacen.Purgas);
        Assert.Contains(otroViejo, Almacen.Carritos);

        // Pasado el minuto vuelve a purgar.
        _tiempo.Avanzar(TimeSpan.FromSeconds(30));
        await _procesador.ProcesarVueltaAsync(CancellationToken.None);
        Assert.Equal(2, Almacen.Purgas);
        Assert.DoesNotContain(otroViejo, Almacen.Carritos);
    }

    [Fact(DisplayName = "024/RF-10: por la bandeja, Agregar → cant:…:2 deja en el buzón la pregunta de cantidad y la confirmación")]
    public async Task Por_la_bandeja_agregar_y_cantidad_dejan_pregunta_y_confirmacion()
    {
        _fabrica.Sucursales.Horarios.AddRange(Enum.GetValues<DiaSemana>()
            .Select(d => HorarioDia.Crear(_restaurante.Id, _sucursal.Id, d, new TimeOnly(0, 0), new TimeOnly(23, 59))));
        var categoria = Categoria.Crear(_restaurante.Id, new DatosCategoria("Caldos", null, 1), Ahora);
        _fabrica.Categorias.Categorias.Add(categoria);
        var platillo = Platillo.Crear(
            _restaurante.Id, categoria.Id, new DatosPlatillo("Pozole Rojo", null, "De la casa", 1, []), Ahora);
        _fabrica.Platillos.Platillos.Add(platillo);
        var variante = Variante.Crear(_restaurante.Id, platillo.Id, new DatosVariante("Regular", 90m, null), Ahora);
        _fabrica.Variantes.Variantes.Add(variante);

        void Boton(string id, string idRespuesta, int segundo) =>
            Almacen.Bandeja.Add(MensajeEntranteWhatsApp.Crear(
                _restaurante.Id, _sucursal.Id, id, ClienteA, Ahora.AddSeconds(segundo),
                TipoMensajeEntrante.RespuestaBoton, null, idRespuesta, Ahora));

        Boton("wamid.agr", PaginadorListasWhatsApp.IdAgregar(platillo.Id), 0);
        Boton("wamid.cant", PaginadorListasWhatsApp.IdCantidad(variante.Id, 2), 1);

        Assert.Equal(2, await _procesador.ProcesarVueltaAsync(CancellationToken.None));

        var contenidos = Almacen.Buzon.Where(m => m.Telefono == ClienteA).Select(m => m.Contenido).ToList();
        Assert.Contains(contenidos, c => c.Contains("¿Cuántos quieres? Toca un botón o escribe un número del 1 al 99."));
        Assert.Contains(contenidos, c => c.Contains("2x Pozole Rojo agregado. Tu carrito: 2 artículos · $180.00"));
        Assert.Equal(2, Assert.Single(Almacen.Carritos).Lineas.Single().Cantidad);
    }

    [Fact(DisplayName = "023/RF-07: mensajes de dos restaurantes en el mismo lote se atienden cada uno con los datos de su tenant")]
    public async Task Dos_restaurantes_en_el_mismo_lote_se_atienden_con_su_propio_contexto()
    {
        var otroRestaurante = _fabrica.SembrarRestaurante("Resto B", "resto-b");
        var otraSucursal = _fabrica.SembrarSucursal(otroRestaurante.Id, "norte", "Norte");
        // Abiertas todo el día para que la respuesta sea la bienvenida con los nombres del tenant.
        foreach (var (r, s) in new[] { (_restaurante.Id, _sucursal.Id), (otroRestaurante.Id, otraSucursal.Id) })
        {
            _fabrica.Sucursales.Horarios.AddRange(Enum.GetValues<DiaSemana>()
                .Select(d => HorarioDia.Crear(r, s, d, new TimeOnly(0, 0), new TimeOnly(23, 59))));
        }

        var deA = Entrante("wamid.ta", ClienteA, "hola", TimeSpan.Zero);
        var deB = MensajeEntranteWhatsApp.Crear(
            otroRestaurante.Id, otraSucursal.Id, "wamid.tb", ClienteA, Ahora, TipoMensajeEntrante.Texto, "hola", null, Ahora);
        Almacen.Bandeja.Add(deB);

        Assert.Equal(2, await _procesador.ProcesarVueltaAsync(CancellationToken.None));

        Assert.Equal(EstadoMensajeEntrante.Procesado, deA.Estado);
        Assert.Equal(EstadoMensajeEntrante.Procesado, deB.Estado);
        var respuestaA = Assert.Single(Almacen.Buzon, m => m.SucursalId == _sucursal.Id);
        var respuestaB = Assert.Single(Almacen.Buzon, m => m.SucursalId == otraSucursal.Id);
        Assert.Equal(_restaurante.Id, respuestaA.RestauranteId);
        Assert.Equal(otroRestaurante.Id, respuestaB.RestauranteId);
        Assert.Contains("Bienvenido a Resto A · Centro.", respuestaA.Contenido);
        Assert.Contains("Bienvenido a Resto B · Norte.", respuestaB.Contenido);
        // Cada conversación quedó en su propia sucursal.
        Assert.Equal(2, Almacen.Conversaciones.Count);
        Assert.Contains(Almacen.Conversaciones, c => c.SucursalId == _sucursal.Id && c.RestauranteId == _restaurante.Id);
        Assert.Contains(Almacen.Conversaciones, c => c.SucursalId == otraSucursal.Id && c.RestauranteId == otroRestaurante.Id);
    }

    [Fact(DisplayName = "023/RF-07: un mensaje que no se encuentra en su ámbito cuenta intentos, queda Fallido a los 3 y el log lleva sólo su id")]
    public async Task Mensaje_fuera_de_ambito_no_queda_pendiente_en_silencio()
    {
        var perdido = Entrante("wamid.p1", ClienteA, "baja", TimeSpan.Zero);
        var siguiente = Entrante("wamid.p2", ClienteA, "hola", TimeSpan.FromSeconds(5));
        Almacen.FueraDeAmbito.Add(perdido.Id);

        // Fuera de ámbito no cuenta como atendido y retiene al siguiente de la conversación.
        Assert.Equal(0, await _procesador.ProcesarVueltaAsync(CancellationToken.None));
        Assert.Equal(1, perdido.Intentos);
        Assert.Equal(EstadoMensajeEntrante.Pendiente, siguiente.Estado);
        Assert.Equal(0, siguiente.Intentos);

        await _procesador.ProcesarVueltaAsync(CancellationToken.None);
        await _procesador.ProcesarVueltaAsync(CancellationToken.None);

        Assert.Equal(EstadoMensajeEntrante.Fallido, perdido.Estado);
        var fallos = _log.Entradas.Where(e => e.Nivel >= LogLevel.Warning).ToList();
        Assert.Equal(3, fallos.Count);
        Assert.All(fallos, e => Assert.Contains(perdido.Id.ToString(), e.Mensaje));
        Assert.All(_log.Entradas, e =>
        {
            Assert.DoesNotContain("5511112222", e.Mensaje);
            Assert.Null(e.Excepcion);
        });
    }

    [Fact(DisplayName = "023/RF-07: cada vuelta atiende como máximo un lote de 50 mensajes")]
    public async Task Cada_vuelta_atiende_un_lote_de_50()
    {
        for (var i = 0; i < 60; i++)
        {
            Entrante($"wamid.l{i}", $"+52551000{i:D4}", "baja", TimeSpan.Zero);
        }

        Assert.Equal(50, await _procesador.ProcesarVueltaAsync(CancellationToken.None));
        Assert.Equal(10, await _procesador.ProcesarVueltaAsync(CancellationToken.None));
    }

    private sealed class TiempoPrueba(DateTimeOffset ahora) : TimeProvider
    {
        private DateTimeOffset _ahora = ahora;

        public override DateTimeOffset GetUtcNow() => _ahora;

        public void Avanzar(TimeSpan tiempo) => _ahora += tiempo;
    }

    private sealed class LogCapturado : ILogger<ProcesadorBandejaWhatsApp>
    {
        public ConcurrentQueue<(LogLevel Nivel, string Mensaje, Exception? Excepcion)> Entradas { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entradas.Enqueue((logLevel, formatter(state, exception), exception));
    }
}
