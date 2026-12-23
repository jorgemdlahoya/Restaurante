using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Restaurante.Application.Features.WhatsApp.Avisos;
using Restaurante.Infrastructure.WhatsApp;

namespace Restaurante.Infrastructure.Tests.WhatsApp;

public sealed class EnviadorWhatsAppCloudTests
{
    private const string Token = "token-de-prueba";
    private const string PhoneNumberId = "109876543210";
    private const string Cliente = "+525512345678";

    private static readonly OrigenWhatsApp Origen = new(Guid.NewGuid(), "+52 55 0000 1111", PhoneNumberId);

    private readonly ManejadorHttpFalso _manejador = new();
    private readonly RegistroLogs<EnviadorWhatsAppCloud> _log = new();
    private readonly EnviadorWhatsAppCloud _enviador;

    public EnviadorWhatsAppCloudTests() =>
        _enviador = new(new ClienteCloudApiWhatsApp(new HttpClient(_manejador), Token), _log);

    private Task<bool> EnviarAsync(AvisoWhatsApp aviso, OrigenWhatsApp? origen = null, CancellationToken ct = default) =>
        _enviador.EnviarAsync(origen ?? Origen, Cliente, aviso, ct);

    private void SeEnvio(string plantilla, string componentes)
    {
        var esperado = $$"""
            {"messaging_product":"whatsapp","recipient_type":"individual","to":"525512345678","type":"template",
             "template":{"name":"{{plantilla}}","language":{"code":"es_MX"},"components":{{componentes}} } }
            """;

        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse(esperado), JsonNode.Parse(_manejador.UltimoCuerpo!)),
            _manejador.UltimoCuerpo);
    }

    private static string CuerpoDeTextos(params string[] textos)
    {
        var parametros = string.Join(",", textos.Select(t => $$"""{"type":"text","text":"{{t}}"}"""));
        return $$"""[{"type":"body","parameters":[{{parametros}}]}]""";
    }

    [Fact(DisplayName = "031/RF-01: el código envía codigo_pedido con el código en body y en el botón url index 0")]
    public async Task El_codigo_envia_la_plantilla_codigo_pedido()
    {
        Assert.True(await EnviarAsync(new AvisoWhatsApp.CodigoPedido("1234")));

        Assert.Equal(1, _manejador.Peticiones);
        Assert.Equal("https://graph.facebook.com/v23.0/109876543210/messages",
            _manejador.UltimaPeticion!.RequestUri!.AbsoluteUri);
        SeEnvio("codigo_pedido", """
            [{"type":"body","parameters":[{"type":"text","text":"1234"}]},
             {"type":"button","sub_type":"url","index":"0","parameters":[{"type":"text","text":"1234"}]}]
            """);
        Assert.Empty(_log.Entradas);
    }

    [Fact(DisplayName = "031/RF-02: orden_lista lleva nombre y número en ese orden")]
    public async Task Orden_lista_lleva_nombre_y_numero()
    {
        Assert.True(await EnviarAsync(new AvisoWhatsApp.OrdenLista("Ana", 7)));

        SeEnvio("orden_lista", CuerpoDeTextos("Ana", "7"));
    }

    [Fact(DisplayName = "031/RF-03: pedido_cancelado lleva número y motivo en ese orden")]
    public async Task Pedido_cancelado_lleva_numero_y_motivo()
    {
        Assert.True(await EnviarAsync(new AvisoWhatsApp.PedidoCancelado(7, "Sin ingredientes")));

        SeEnvio("pedido_cancelado", CuerpoDeTextos("7", "Sin ingredientes"));
    }

    [Fact(DisplayName = "031/RF-04: el nombre y el motivo se limpian antes de enviarse")]
    public async Task El_nombre_y_el_motivo_se_limpian()
    {
        await EnviarAsync(new AvisoWhatsApp.OrdenLista("Ana\nMaría", 7));
        SeEnvio("orden_lista", CuerpoDeTextos("Ana María", "7"));

        await EnviarAsync(new AvisoWhatsApp.PedidoCancelado(7, "Se fue\tla luz."));
        SeEnvio("pedido_cancelado", CuerpoDeTextos("7", "Se fue la luz"));
    }

    [Theory(DisplayName = "031/RF-05: sin PhoneNumberId devuelve false y no hace petición")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Sin_phone_number_id_no_hace_peticion(string? phoneNumberId)
    {
        var enviado = await EnviarAsync(
            new AvisoWhatsApp.CodigoPedido("1234"), Origen with { PhoneNumberId = phoneNumberId });

        Assert.False(enviado);
        Assert.Equal(0, _manejador.Peticiones);
        ElFalloSeRegistro("codigo_pedido", null);
    }

    [Fact(DisplayName = "031/RF-06: con fallo del cliente devuelve false y registra sucursal, teléfono enmascarado, tipo y código de Meta")]
    public async Task Con_fallo_devuelve_false_y_lo_registra()
    {
        _manejador.Responder(HttpStatusCode.BadRequest, """{"error":{"code":131030}}""");

        Assert.False(await EnviarAsync(new AvisoWhatsApp.OrdenLista("Ana", 7)));

        ElFalloSeRegistro("orden_lista", 131030);
    }

    [Fact(DisplayName = "031/RF-06: una cancelación pedida en ct se propaga desde el enviador")]
    public async Task La_cancelacion_pedida_se_propaga()
    {
        using var cancelacion = new CancellationTokenSource();
        await cancelacion.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => EnviarAsync(new AvisoWhatsApp.CodigoPedido("1234"), ct: cancelacion.Token));
    }

    [Theory(DisplayName = "031/RNF-01: el log no contiene el token, el teléfono completo ni el código")]
    [InlineData(null)]
    [InlineData(PhoneNumberId)]
    public async Task El_log_no_contiene_datos_sensibles(string? phoneNumberId)
    {
        _manejador.Responder(HttpStatusCode.BadRequest,
            """{"error":{"message":"Código 987654 para +525512345678","code":131030}}""");

        await EnviarAsync(new AvisoWhatsApp.CodigoPedido("987654"), Origen with { PhoneNumberId = phoneNumberId });

        var entrada = Assert.Single(_log.Entradas);
        var textos = entrada.Estado.Select(p => p.Value?.ToString() ?? "").Append(entrada.Mensaje).ToList();
        foreach (var prohibido in new[] { Token, Cliente, "5512345678", "987654" })
            Assert.DoesNotContain(textos, t => t.Contains(prohibido, StringComparison.Ordinal));
    }

    private void ElFalloSeRegistro(string plantilla, int? codigo)
    {
        var entrada = Assert.Single(_log.Entradas);
        Assert.Equal(LogLevel.Warning, entrada.Nivel);
        var estado = entrada.Estado.ToDictionary(p => p.Key, p => p.Value);
        Assert.Equal(Origen.SucursalId, estado["SucursalId"]);
        Assert.Equal("•••5678", estado["TelefonoEnmascarado"]);
        Assert.Equal(plantilla, estado["Plantilla"]);
        Assert.Equal(codigo, estado["CodigoErrorMeta"]);
    }
}
