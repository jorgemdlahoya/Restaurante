using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Pedidos.ExpirarPedidosPendientes;
using Restaurante.Domain.Pedidos;
using Restaurante.WebApi.Servicios;
using Restaurante.WebApi.Tests.Infraestructura;

namespace Restaurante.WebApi.Tests.Pedidos;

/// <summary>Expiración en segundo plano de los pedidos web sin confirmar (016/RF-12).</summary>
[Collection(ColeccionApi.Nombre)]
public sealed class ExpiracionPedidosTests : IDisposable
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero);
    private const string Codigo = "4821";

    private readonly RelojFijo _reloj = new(Ahora);
    private readonly FabricaApi _fabrica;
    private readonly Pedido _pedido;

    public ExpiracionPedidosTests()
    {
        _fabrica = new FabricaApi
        {
            AjustarServicios = servicios =>
            {
                servicios.RemoveAll<IReloj>();
                servicios.AddSingleton<IReloj>(_reloj);
            },
        };
        var restaurante = _fabrica.SembrarRestaurante("Resto A", "resto-a");
        var centro = _fabrica.SembrarSucursal(restaurante.Id, "centro", "Centro");
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Agua", "Regular", true, 30m, Array.Empty<GrupoOfrecido>());
        var linea = new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 1, 30m);
        _pedido = Pedido.Crear(restaurante.Id, centro.Id, 3, new DateOnly(2026, 11, 24), CanalPedido.Web,
            "José Ñúñez", "+525512345678", [linea], Guid.NewGuid(), Ahora);
        _fabrica.Pedidos.Pedidos.Add(_pedido);
        _fabrica.Pedidos.Verificaciones.Add(
            VerificacionPedido.Crear(restaurante.Id, centro.Id, _pedido.Id, Codigo, Ahora.AddMinutes(10), _pedido.LimiteConfirmacion));
    }

    public void Dispose() => _fabrica.Dispose();

    [Fact(DisplayName = "016/RF-12: tras expirar, confirmar responde Tu pedido expiró")]
    public async Task Tras_expirar_confirmar_responde_pedido_expirado()
    {
        // La fábrica quita el servicio en segundo plano: la prueba envía el comando a mano.
        Assert.DoesNotContain(_fabrica.Services.GetServices<IHostedService>(), s => s is ServicioExpiracionPedidos);
        _reloj.Ahora = _pedido.LimiteConfirmacion.AddSeconds(1);

        int expirados;
        using (var ambito = _fabrica.Services.CreateScope())
        {
            expirados = await ambito.ServiceProvider.GetRequiredService<ISender>()
                .Send(new ExpirarPedidosPendientesCommand());
        }

        Assert.Equal(1, expirados);
        Assert.Equal(EstadoPedido.Expirada, _pedido.Estado);

        var respuesta = await _fabrica.CreateClient().PostAsJsonAsync(
            $"/api/r/resto-a/s/centro/pedidos/{_pedido.Id}/confirmacion", new { codigo = Codigo });
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal("Conflicto", json.RootElement.GetProperty("title").GetString());
        Assert.Equal("Tu pedido expiró. Vuelve a hacerlo", json.RootElement.GetProperty("detail").GetString());
        Assert.Equal(EstadoPedido.Expirada, _pedido.Estado);
    }

    [Fact(DisplayName = "016/RF-12: la API registra el servicio de expiración cada 60 segundos")]
    public void La_api_registra_el_servicio()
    {
        var servicios = new ServiceCollection()
            .AddWebApiServices(FabricaApi.ClaveJwt, ["http://localhost:5173"]);

        Assert.Contains(servicios, d =>
            d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(ServicioExpiracionPedidos));
        Assert.Equal(TimeSpan.FromSeconds(60), ServicioExpiracionPedidos.Periodo);
    }

    [Fact(DisplayName = "016/RF-12: una vuelta del servicio que falla no lo detiene")]
    public async Task Una_vuelta_que_falla_no_detiene_el_servicio()
    {
        var emisor = new EmisorExpiracion(new InvalidOperationException("base caída"), 2);
        var tiempo = new TiempoManual();
        var log = new LogCapturado<ServicioExpiracionPedidos>();
        var proveedor = new ServiceCollection()
            .AddScoped<ISender>(_ => emisor.NuevoAmbito())
            .BuildServiceProvider();
        using var servicio = new ServicioExpiracionPedidos(
            proveedor.GetRequiredService<IServiceScopeFactory>(), tiempo, log);

        await servicio.StartAsync(CancellationToken.None);
        var temporizador = await tiempo.EsperarTemporizadorAsync();
        Assert.Equal(TimeSpan.FromSeconds(60), temporizador.Periodo);

        temporizador.Disparar();
        await EsperarAsync(() => emisor.Llamadas == 1 && log.Entradas.Any(e => e.Nivel == LogLevel.Error));
        temporizador.Disparar();
        await EsperarAsync(() => emisor.Llamadas == 2 && log.Entradas.Any(e => e.Mensaje.Contains('2')));

        await servicio.StopAsync(CancellationToken.None);

        var error = Assert.Single(log.Entradas, e => e.Nivel == LogLevel.Error);
        Assert.IsType<InvalidOperationException>(error.Excepcion);
        Assert.Contains(log.Entradas, e => e.Nivel == LogLevel.Information && e.Mensaje.Contains("2 pedidos"));
        // Cada vuelta usa su propio ámbito de DI.
        Assert.Equal(2, emisor.Ambitos);
        Assert.Null(servicio.ExecuteTask?.Exception);
    }

    private static async Task EsperarAsync(Func<bool> condicion)
    {
        var limite = DateTime.UtcNow.AddSeconds(5);
        while (!condicion())
        {
            Assert.True(DateTime.UtcNow < limite, "La condición no se cumplió en 5 s.");
            await Task.Delay(10);
        }
    }

    /// <summary>
    /// <see cref="ISender"/> de prueba: la primera vuelta lanza <c>fallo</c>; las siguientes responden <c>expirados</c>.
    /// </summary>
    private sealed class EmisorExpiracion(Exception fallo, int expirados)
    {
        private readonly Exception _fallo = fallo;
        private readonly int _expirados = expirados;
        private int _llamadas;
        private int _ambitos;

        public int Llamadas => Volatile.Read(ref _llamadas);

        public int Ambitos => Volatile.Read(ref _ambitos);

        public ISender NuevoAmbito()
        {
            Interlocked.Increment(ref _ambitos);
            return new Emisor(this);
        }

        private sealed class Emisor(EmisorExpiracion dueno) : ISender
        {
            public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
            {
                Assert.IsType<ExpirarPedidosPendientesCommand>(request);
                return Interlocked.Increment(ref dueno._llamadas) == 1
                    ? Task.FromException<TResponse>(dueno._fallo)
                    : Task.FromResult((TResponse)(object)dueno._expirados);
            }

            public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
                where TRequest : IRequest => throw new NotSupportedException();

            public Task<object?> Send(object request, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
                IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();
        }
    }

    /// <summary><see cref="TimeProvider"/> cuyos temporizadores sólo avanzan con <see cref="Temporizador.Disparar"/>.</summary>
    private sealed class TiempoManual : TimeProvider
    {
        private readonly TaskCompletionSource<Temporizador> _creado = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var temporizador = new Temporizador(callback, state, period);
            _creado.TrySetResult(temporizador);
            return temporizador;
        }

        public Task<Temporizador> EsperarTemporizadorAsync() => _creado.Task.WaitAsync(TimeSpan.FromSeconds(5));

        public sealed class Temporizador(TimerCallback callback, object? state, TimeSpan periodo) : ITimer
        {
            public TimeSpan Periodo { get; private set; } = periodo;

            public void Disparar() => callback(state);

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                Periodo = period;
                return true;
            }

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class LogCapturado<T> : ILogger<T>
    {
        public ConcurrentQueue<(LogLevel Nivel, string Mensaje, Exception? Excepcion)> Entradas { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entradas.Enqueue((logLevel, formatter(state, exception), exception));
    }
}
