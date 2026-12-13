using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.WhatsApp;
using Restaurante.WebApi.Servicios;
using Restaurante.WebApi.Tests.Infraestructura;

namespace Restaurante.WebApi.Tests.WhatsApp;

/// <summary>Atender mensajes con carrito a través del procesador de la bandeja, con todos los registros capturados (024/RNF-01).</summary>
[Collection(ColeccionApi.Nombre)]
public sealed class AtenderMensajeWhatsAppTests : IDisposable
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 12, 18, 0, 0, TimeSpan.Zero);
    private const string Telefono = "+525511112222";
    private const string NombrePlatillo = "Pozole Rojo Especial";

    private readonly List<string> _entradasLog = [];
    private readonly FabricaApi _fabrica;
    private readonly ProcesadorBandejaWhatsApp _procesador;
    private readonly Guid _restauranteId;
    private readonly Guid _sucursalId;
    private readonly Variante _variante;

    public AtenderMensajeWhatsAppTests()
    {
        _fabrica = new FabricaApi
        {
            AjustarServicios = servicios =>
            {
                servicios.RemoveAll<IReloj>();
                servicios.AddSingleton<IReloj>(new RelojFijo(Ahora));
                servicios.AddLogging(b => b.AddProvider(new ProveedorLog(_entradasLog)));
            },
        };
        var restaurante = _fabrica.SembrarRestaurante("Resto A", "resto-a");
        var sucursal = _fabrica.SembrarSucursal(restaurante.Id, "centro", "Centro");
        _restauranteId = restaurante.Id;
        _sucursalId = sucursal.Id;
        _fabrica.Sucursales.Horarios.AddRange(Enum.GetValues<DiaSemana>()
            .Select(d => HorarioDia.Crear(restaurante.Id, sucursal.Id, d, new TimeOnly(0, 0), new TimeOnly(23, 59))));
        var categoria = Categoria.Crear(restaurante.Id, new DatosCategoria("Caldos", null, 1), Ahora);
        _fabrica.Categorias.Categorias.Add(categoria);
        var platillo = Platillo.Crear(restaurante.Id, categoria.Id, new DatosPlatillo(NombrePlatillo, null, "De la casa", 1, []), Ahora);
        _fabrica.Platillos.Platillos.Add(platillo);
        _variante = Variante.Crear(restaurante.Id, platillo.Id, new DatosVariante("Regular", 90m, null), Ahora);
        _fabrica.Variantes.Variantes.Add(_variante);
        _procesador = new ProcesadorBandejaWhatsApp(
            _fabrica.Services.GetRequiredService<IServiceScopeFactory>(),
            TimeProvider.System,
            _fabrica.Services.GetRequiredService<ILogger<ProcesadorBandejaWhatsApp>>());
    }

    public void Dispose() => _fabrica.Dispose();

    private void Entrante(string id, TipoMensajeEntrante tipo, string? texto, string? idRespuesta, int segundo) =>
        _fabrica.WhatsAppAlmacen.Bandeja.Add(MensajeEntranteWhatsApp.Crear(
            _restauranteId, _sucursalId, id, Telefono, Ahora.AddSeconds(segundo), tipo, texto, idRespuesta, Ahora));

    [Fact(DisplayName = "024/RNF-01: el log de atender un mensaje con carrito no contiene el teléfono ni el nombre del platillo")]
    public async Task El_log_no_contiene_telefono_ni_platillo()
    {
        Entrante("wamid.1", TipoMensajeEntrante.RespuestaBoton, null, PaginadorListasWhatsApp.IdCantidad(_variante.Id, 2), 0);
        Entrante("wamid.2", TipoMensajeEntrante.Texto, "carrito por favor ya", null, 1);
        Entrante("wamid.3", TipoMensajeEntrante.Texto, "CARRITO", null, 2);
        Entrante("wamid.4", TipoMensajeEntrante.Texto, "hola", null, 3);

        Assert.Equal(4, await _procesador.ProcesarVueltaAsync(CancellationToken.None));

        // El flujo sí llegó al carrito: el resumen sale con el nombre del platillo.
        var almacen = _fabrica.WhatsAppAlmacen;
        Assert.Equal(2, Assert.Single(almacen.Carritos).Lineas.Single().Cantidad);
        Assert.Contains(almacen.Buzon, m => Cuerpos(m).Any(c => c.Contains($"2x {NombrePlatillo} · $180.00")));
        Assert.Contains(almacen.Buzon, m => Cuerpos(m).Any(c => c.StartsWith("Tienes 2 artículos")));

        lock (_entradasLog)
        {
            Assert.NotEmpty(_entradasLog);
            Assert.All(_entradasLog, e =>
            {
                Assert.DoesNotContain("5511112222", e);
                Assert.DoesNotContain(NombrePlatillo, e);
                Assert.DoesNotContain("Pozole", e);
                Assert.DoesNotContain("carrito por favor", e);
                Assert.DoesNotContain("Tu carrito", e);
            });
        }
    }

    [Fact(DisplayName = "025/RNF-01: el log de atender el nombre y la confirmación no contiene el teléfono, el nombre ni el platillo")]
    public async Task El_log_del_cierre_no_contiene_telefono_nombre_ni_platillo()
    {
        const string Nombre = "Ximena Quiroga";
        File.WriteAllText(Path.Combine(_fabrica.CarpetaAvisos, "resto-a.json"), Aviso);
        Entrante("wamid.1", TipoMensajeEntrante.RespuestaBoton, null, PaginadorListasWhatsApp.IdCantidad(_variante.Id, 2), 0);
        Entrante("wamid.2", TipoMensajeEntrante.Texto, "terminar", null, 1);
        Entrante("wamid.3", TipoMensajeEntrante.Texto, Nombre, null, 2);
        Assert.Equal(3, await _procesador.ProcesarVueltaAsync(CancellationToken.None));

        var almacen = _fabrica.WhatsAppAlmacen;
        var carrito = Assert.Single(almacen.Carritos);
        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, carrito.PasoCierre);
        Entrante(
            "wamid.4", TipoMensajeEntrante.RespuestaBoton, null,
            PaginadorListasWhatsApp.IdConfirmar(carrito.Id, carrito.VersionResumen), 3);
        Assert.Equal(1, await _procesador.ProcesarVueltaAsync(CancellationToken.None));

        // El flujo sí llegó al registro: el pedido existe y el ticket sale con el nombre y el platillo.
        var pedido = Assert.Single(_fabrica.Pedidos.Pedidos);
        Assert.Equal(Nombre, pedido.NombreCliente);
        Assert.Contains(almacen.Buzon, m => Cuerpos(m).Any(c => c.StartsWith($"✅ Pedido #{pedido.Numero} confirmado")
            && c.Contains(Nombre) && c.Contains(NombrePlatillo)));

        lock (_entradasLog)
        {
            Assert.NotEmpty(_entradasLog);
            Assert.All(_entradasLog, e =>
            {
                Assert.DoesNotContain("5511112222", e);
                Assert.DoesNotContain("Ximena", e);
                Assert.DoesNotContain("Quiroga", e);
                Assert.DoesNotContain(NombrePlatillo, e);
                Assert.DoesNotContain("Pozole", e);
                Assert.DoesNotContain("Tu pedido", e);
            });
        }
    }

    private const string Aviso = """
        {
          "version": "2026-11-10",
          "fechaActualizacion": "2026-11-10",
          "titulo": "Aviso de privacidad",
          "responsable": { "razonSocial": "Resto A SA", "domicilio": "Calle 1", "correoContacto": "p@resto-a.mx" },
          "secciones": [ { "titulo": "Datos", "parrafos": ["Uno"] } ],
          "textoConsentimiento": "Acepto",
          "textoBienvenidaWhatsApp": "Hola"
        }
        """;

    private static IEnumerable<string> Cuerpos(MensajeBuzonWhatsApp mensaje)
    {
        using var json = JsonDocument.Parse(mensaje.Contenido);
        return Textos(json.RootElement).ToList();
    }

    private static IEnumerable<string> Textos(JsonElement elemento)
    {
        switch (elemento.ValueKind)
        {
            case JsonValueKind.String:
                yield return elemento.GetString()!;
                break;
            case JsonValueKind.Object:
                foreach (var propiedad in elemento.EnumerateObject())
                {
                    foreach (var texto in Textos(propiedad.Value))
                    {
                        yield return texto;
                    }
                }

                break;
            case JsonValueKind.Array:
                foreach (var item in elemento.EnumerateArray())
                {
                    foreach (var texto in Textos(item))
                    {
                        yield return texto;
                    }
                }

                break;
        }
    }

    private sealed class ProveedorLog(List<string> entradas) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoria) => new Registro(entradas);

        public void Dispose()
        {
        }

        private sealed class Registro(List<string> entradas) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                var texto = formatter(state, exception) + (exception is null ? string.Empty : " " + exception);
                lock (entradas)
                {
                    entradas.Add(texto);
                }
            }
        }
    }
}
