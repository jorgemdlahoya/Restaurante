using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Restaurante.Application.Features.WhatsApp.Avisos;
using Restaurante.Infrastructure.WhatsApp;

namespace Restaurante.Infrastructure.Tests.WhatsApp;

public sealed class EnviadorWhatsAppRegistroTests
{
    private const string Sucursal = "+52 55 0000 1111";
    private const string Cliente = "+52 55 1234 4567";

    private sealed record Entrada(LogLevel Nivel, string Mensaje, IReadOnlyList<KeyValuePair<string, object?>> Estado);

    private sealed class RegistroLogs<T> : ILogger<T>
    {
        public ConcurrentQueue<Entrada> Entradas { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var pares = state as IReadOnlyList<KeyValuePair<string, object?>> ?? [];
            Entradas.Enqueue(new Entrada(logLevel, formatter(state, exception), pares));
        }
    }

    private static readonly OrigenWhatsApp Origen = new(Guid.NewGuid(), Sucursal, null);

    private static async Task<Entrada> EnviarYObtenerEntradaAsync(AvisoWhatsApp aviso)
    {
        var log = new RegistroLogs<EnviadorWhatsAppRegistro>();
        await new EnviadorWhatsAppRegistro(log).EnviarAsync(Origen, Cliente, aviso, CancellationToken.None);
        return Assert.Single(log.Entradas);
    }

    private static void NoContiene(Entrada entrada, params string[] prohibidos)
    {
        var textos = entrada.Estado.Select(p => p.Value?.ToString() ?? "").Append(entrada.Mensaje).ToList();
        foreach (var prohibido in prohibidos)
            Assert.DoesNotContain(textos, t => t.Contains(prohibido, StringComparison.Ordinal));
        Assert.DoesNotContain(entrada.Estado, p => p.Key is "TelefonoCliente" or "Texto");
    }

    [Fact(DisplayName = "019/RF-01: registra una sola entrada Information con sucursal, teléfono enmascarado y longitud")]
    public async Task Registra_una_entrada_con_sucursal_telefono_enmascarado_y_longitud()
    {
        var aviso = new AvisoWhatsApp.CodigoPedido("999");

        var entrada = await EnviarYObtenerEntradaAsync(aviso);

        Assert.Equal(LogLevel.Information, entrada.Nivel);
        Assert.Equal($"WhatsApp desde {Sucursal} a •••4567 ({aviso.TextoSimulado().Length} caracteres)", entrada.Mensaje);
    }

    [Fact(DisplayName = "019/RF-02: el log no contiene el teléfono ni el texto del código de confirmación")]
    public async Task El_log_no_contiene_telefono_ni_codigo()
    {
        var entrada = await EnviarYObtenerEntradaAsync(new AvisoWhatsApp.CodigoPedido("123456"));

        NoContiene(entrada, "+52 55 1234 4567", "525512344567", "5512344567", "123456", "código de verificación");
    }

    [Fact(DisplayName = "019/RF-02: el log no contiene el motivo libre de la cancelación")]
    public async Task El_log_no_contiene_el_motivo_de_cancelacion()
    {
        var entrada = await EnviarYObtenerEntradaAsync(new AvisoWhatsApp.PedidoCancelado(7, "Se fue la luz"));

        NoContiene(entrada, "Se fue la luz", "Tu pedido");
    }

    [Theory(DisplayName = "019/RF-03: enmascara con ••• y los 4 últimos dígitos")]
    [InlineData("+52 55 1234 4567", "•••4567")]
    [InlineData("5512344567", "•••4567")]
    [InlineData("55-1234-4567", "•••4567")]
    [InlineData("12345", "•••2345")]
    public void Enmascara_con_los_cuatro_ultimos_digitos(string telefono, string esperado) =>
        Assert.Equal(esperado, EnviadorWhatsAppRegistro.EnmascararTelefono(telefono));

    [Theory(DisplayName = "019/RF-04: con 4 dígitos o menos, vacío o nulo devuelve sólo •••")]
    [InlineData("4567")]
    [InlineData("12")]
    [InlineData("+ -")]
    [InlineData("")]
    [InlineData(null)]
    public void Con_pocos_digitos_vacio_o_nulo_devuelve_solo_el_prefijo(string? telefono) =>
        Assert.Equal("•••", EnviadorWhatsAppRegistro.EnmascararTelefono(telefono));

    [Fact(DisplayName = "019/RNF-01: el prefijo no revela la longitud del teléfono")]
    public void El_prefijo_no_revela_la_longitud()
    {
        var corto = EnviadorWhatsAppRegistro.EnmascararTelefono("12345678");
        var largo = EnviadorWhatsAppRegistro.EnmascararTelefono("5215512344567");

        Assert.StartsWith("•••", corto);
        Assert.StartsWith("•••", largo);
        Assert.Equal(7, corto.Length);
        Assert.Equal(7, largo.Length);
    }

    [Fact(DisplayName = "019/RF-05: EnviarAsync devuelve true")]
    public async Task EnviarAsync_devuelve_true()
    {
        var log = new RegistroLogs<EnviadorWhatsAppRegistro>();

        var enviado = await new EnviadorWhatsAppRegistro(log).EnviarAsync(
            Origen, Cliente, new AvisoWhatsApp.OrdenLista("Ana", 7), CancellationToken.None);

        Assert.True(enviado);
    }
}
