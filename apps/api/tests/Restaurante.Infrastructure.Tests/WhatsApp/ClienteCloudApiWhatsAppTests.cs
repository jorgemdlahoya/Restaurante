using System.Net;
using Restaurante.Infrastructure.WhatsApp;

namespace Restaurante.Infrastructure.Tests.WhatsApp;

public sealed class ClienteCloudApiWhatsAppTests
{
    private const string Token = "token-de-prueba";
    private const string PhoneNumberId = "109876543210";
    private const string Cuerpo = """{"messaging_product":"whatsapp","to":"525512345678","nombre":"Muñoz"}""";

    private readonly ManejadorHttpFalso _manejador = new();
    private readonly ClienteCloudApiWhatsApp _cliente;

    public ClienteCloudApiWhatsAppTests() => _cliente = new(new HttpClient(_manejador), Token);

    private Task<ResultadoEnvioCloud> EnviarAsync(CancellationToken ct = default) =>
        _cliente.EnviarAsync(PhoneNumberId, Cuerpo, ct);

    [Fact(DisplayName = "031/RF-11: hace POST a graph.facebook.com/v23.0/{phoneNumberId}/messages con Bearer y el cuerpo tal cual")]
    public async Task Hace_post_con_bearer_y_el_cuerpo_tal_cual()
    {
        await EnviarAsync();

        var peticion = _manejador.UltimaPeticion!;
        Assert.Equal(1, _manejador.Peticiones);
        Assert.Equal(HttpMethod.Post, peticion.Method);
        Assert.Equal("https://graph.facebook.com/v23.0/109876543210/messages", peticion.RequestUri!.AbsoluteUri);
        Assert.Equal("Bearer", peticion.Headers.Authorization!.Scheme);
        Assert.Equal(Token, peticion.Headers.Authorization.Parameter);
        Assert.Equal("application/json", peticion.Content!.Headers.ContentType!.MediaType);
        Assert.Equal("utf-8", peticion.Content.Headers.ContentType.CharSet);
        Assert.Equal(Cuerpo, _manejador.UltimoCuerpo);
    }

    [Fact(DisplayName = "031/RF-11: el token no queda en los encabezados por defecto del HttpClient compartido")]
    public async Task El_token_no_queda_en_el_http_client()
    {
        var http = new HttpClient(_manejador);

        await new ClienteCloudApiWhatsApp(http, Token).EnviarAsync(PhoneNumberId, Cuerpo, CancellationToken.None);

        Assert.Null(http.DefaultRequestHeaders.Authorization);
    }

    [Fact(DisplayName = "031/RF-06: 200 con messages[0].id es éxito")]
    public async Task Respuesta_con_id_de_mensaje_es_exito()
    {
        _manejador.Responder(HttpStatusCode.OK, """{"messages":[{"id":"wamid.ABC"}]}""");

        Assert.Equal(new ResultadoEnvioCloud(true, null), await EnviarAsync());
    }

    [Theory(DisplayName = "031/RF-06: 200 sin messages es fallo sin código")]
    [InlineData("{}")]
    [InlineData("""{"messages":[]}""")]
    [InlineData("""{"messages":[{}]}""")]
    [InlineData("""{"messages":[{"id":""}]}""")]
    [InlineData("""{"messages":[{"id":7}]}""")]
    [InlineData("""{"messages":["wamid"]}""")]
    [InlineData("""{"messages":{"id":"wamid"}}""")]
    [InlineData("[]")]
    [InlineData("no es json")]
    [InlineData("")]
    public async Task Respuesta_200_sin_id_de_mensaje_es_fallo(string cuerpo)
    {
        _manejador.Responder(HttpStatusCode.OK, cuerpo);

        Assert.Equal(new ResultadoEnvioCloud(false, null), await EnviarAsync());
    }

    [Fact(DisplayName = "031/RF-06: 400 con error.code 131030 devuelve el código")]
    public async Task Error_de_meta_devuelve_el_codigo()
    {
        _manejador.Responder(HttpStatusCode.BadRequest,
            """{"error":{"message":"Recipient phone number not in allowed list","code":131030}}""");

        Assert.Equal(new ResultadoEnvioCloud(false, 131030), await EnviarAsync());
    }

    [Theory(DisplayName = "031/RF-06: 500 sin JSON es fallo sin código")]
    [InlineData("<html>Internal Server Error</html>")]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("""{"error":"fallo"}""")]
    [InlineData("""{"error":{"code":"131030"}}""")]
    [InlineData("""{"error":{"code":1.5}}""")]
    [InlineData("""{"messages":[{"id":"wamid.ABC"}]}""")]
    public async Task Error_sin_codigo_legible_es_fallo_sin_codigo(string cuerpo)
    {
        _manejador.Responder(HttpStatusCode.InternalServerError, cuerpo);

        Assert.Equal(new ResultadoEnvioCloud(false, null), await EnviarAsync());
    }

    [Fact(DisplayName = "031/RF-06: TaskCanceledException sin ct cancelado es fallo")]
    public async Task Tiempo_agotado_es_fallo()
    {
        _manejador.Lanzar(new TaskCanceledException("tiempo agotado"));

        Assert.Equal(new ResultadoEnvioCloud(false, null), await EnviarAsync());
    }

    [Fact(DisplayName = "031/RF-06: HttpRequestException es fallo")]
    public async Task Error_de_red_es_fallo()
    {
        _manejador.Lanzar(new HttpRequestException("sin red"));

        Assert.Equal(new ResultadoEnvioCloud(false, null), await EnviarAsync());
    }

    [Fact(DisplayName = "031/RF-06: el HttpClient de producción espera como máximo 10 segundos")]
    public void El_http_client_de_produccion_espera_diez_segundos()
    {
        using var http = ClienteCloudApiWhatsApp.CrearHttpClient();

        Assert.Equal(TimeSpan.FromSeconds(10), http.Timeout);
    }

    [Fact(DisplayName = "031/RF-09: una cancelación pedida en ct se propaga")]
    public async Task La_cancelacion_pedida_se_propaga()
    {
        using var cancelacion = new CancellationTokenSource();
        await cancelacion.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => EnviarAsync(cancelacion.Token));
    }
}
