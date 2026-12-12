using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.WhatsApp;
using Restaurante.WebApi.Servicios;
using Restaurante.WebApi.Tests.Infraestructura;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.WebApi.Tests.WhatsApp;

/// <summary>Webhook de WhatsApp: verificación, firma, recepción idempotente y de punta a punta (023/RF-01..RF-04, RF-08, RF-25).</summary>
[Collection(ColeccionApi.Nombre)]
public sealed class WebhookWhatsAppTests : IDisposable
{
    private const string Telefono = "+525511112222";
    private const string WaId = "5215511112222";
    private const string PhoneNumberId = "111";
    private const string TextoCliente = "quiero ver el menu por favor";

    private readonly List<string> _entradasLog = [];
    private readonly FabricaApi _fabrica;
    private readonly HttpClient _http;
    private readonly RestauranteEntidad _restaurante;
    private readonly Sucursal _sucursal;
    private readonly Categoria _categoria;
    private readonly Variante _variante;

    public WebhookWhatsAppTests()
    {
        _fabrica = Crear(entorno =>
        {
            FabricaApi.AjustarWebhookWhatsApp(entorno);
            FabricaApi.AjustarModoPruebas(entorno);
        });
        (_restaurante, _sucursal, _categoria, _variante) = Sembrar(_fabrica);
        _http = _fabrica.CreateClient();
    }

    public void Dispose()
    {
        _http.Dispose();
        _fabrica.Dispose();
    }

    private FabricaApi Crear(Action<Dictionary<string, string?>>? entorno) => new(entorno)
    {
        AjustarServicios = servicios => servicios.AddLogging(b => b.AddProvider(new ProveedorLog(_entradasLog))),
    };

    private static (RestauranteEntidad, Sucursal, Categoria, Variante) Sembrar(FabricaApi fabrica)
    {
        var ahora = DateTimeOffset.UtcNow;
        var restaurante = fabrica.SembrarRestaurante("Resto A", "resto-a");
        var sucursal = fabrica.SembrarSucursal(restaurante.Id, "centro", "Centro");
        sucursal.Editar(new DatosSucursal(
            "Centro", "Calle 1", "+525500000000", "+525500000001", PhoneNumberId, "S", ZonasHorarias.PorDefecto));
        // Abierta todo el día para que el bot responda con la bienvenida.
        fabrica.Sucursales.Horarios.AddRange(Enum.GetValues<DiaSemana>()
            .Select(d => HorarioDia.Crear(restaurante.Id, sucursal.Id, d, new TimeOnly(0, 0), new TimeOnly(23, 59))));
        var categoria = Categoria.Crear(restaurante.Id, new DatosCategoria("Antojitos", null, 1), ahora);
        fabrica.Categorias.Categorias.Add(categoria);
        var platillo = Platillo.Crear(restaurante.Id, categoria.Id, new DatosPlatillo("Tacos", null, "De la casa", 1, []), ahora);
        fabrica.Platillos.Platillos.Add(platillo);
        var variante = Variante.Crear(restaurante.Id, platillo.Id, new DatosVariante("Regular", 50m, null), ahora);
        fabrica.Variantes.Variantes.Add(variante);
        return (restaurante, sucursal, categoria, variante);
    }

    private static string Firmar(byte[] cuerpo, string secreto = FabricaApi.SecretoWebhookWhatsApp) =>
        "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secreto), cuerpo));

    private static string Notificacion(string id, string cuerpoMensaje) =>
        """
        {"object":"whatsapp_business_account","entry":[{"id":"WABA1","changes":[{"field":"messages","value":{"messaging_product":"whatsapp",
        "metadata":{"display_phone_number":"15550001111","phone_number_id":"@PHONE@"},
        "contacts":[{"profile":{"name":"Cliente"},"wa_id":"@WAID@"}],
        "messages":[{"from":"@WAID@","id":"@ID@","timestamp":"@TS@",@CUERPO@}]}}]}]}
        """
        .Replace("@PHONE@", PhoneNumberId)
        .Replace("@WAID@", WaId)
        .Replace("@ID@", id)
        .Replace("@TS@", DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString())
        .Replace("@CUERPO@", cuerpoMensaje);

    private static string Texto(string texto) => "\"type\":\"text\",\"text\":{\"body\":\"" + texto + "\"}";

    private static string RespuestaLista(string id) =>
        "\"type\":\"interactive\",\"interactive\":{\"type\":\"list_reply\",\"list_reply\":{\"id\":\"" + id + "\",\"title\":\"x\"}}";

    private async Task<HttpResponseMessage> PostAsync(string json, string? firma = null, bool sinFirma = false)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/whatsapp/webhook")
        {
            Content = new ByteArrayContent(bytes),
        };
        peticion.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        if (!sinFirma)
        {
            peticion.Headers.TryAddWithoutValidation("X-Hub-Signature-256", firma ?? Firmar(bytes));
        }

        return await _http.SendAsync(peticion);
    }

    private ProcesadorBandejaWhatsApp Procesador() => new(
        _fabrica.Services.GetRequiredService<IServiceScopeFactory>(),
        TimeProvider.System,
        _fabrica.Services.GetRequiredService<ILogger<ProcesadorBandejaWhatsApp>>());

    private AlmacenWhatsApp Almacen => _fabrica.WhatsAppAlmacen;

    private static string Url(string modo, string token, string desafio) =>
        $"/api/whatsapp/webhook?hub.mode={modo}&hub.verify_token={token}&hub.challenge={desafio}";

    [Fact(DisplayName = "023/RF-01: con el token correcto responde el challenge como texto")]
    public async Task Con_el_token_correcto_responde_el_challenge()
    {
        var respuesta = await _http.GetAsync(Url("subscribe", FabricaApi.TokenWebhookWhatsApp, "1158201444"));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.StartsWith("text/plain", respuesta.Content.Headers.ContentType?.MediaType + "");
        Assert.Equal("1158201444", await respuesta.Content.ReadAsStringAsync());
    }

    [Theory(DisplayName = "023/RF-01: token o modo incorrectos → 403")]
    [InlineData("subscribe", "otro-token")]
    [InlineData("subscribe", "")]
    [InlineData("unsubscribe", FabricaApi.TokenWebhookWhatsApp)]
    [InlineData("", FabricaApi.TokenWebhookWhatsApp)]
    public async Task Token_o_modo_incorrectos_dan_403(string modo, string token)
    {
        var respuesta = await _http.GetAsync(Url(modo, token, "123"));

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact(DisplayName = "023/RF-01: sin parámetros de verificación → 403")]
    public async Task Sin_parametros_da_403()
    {
        var respuesta = await _http.GetAsync("/api/whatsapp/webhook");

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact(DisplayName = "023/RF-02: sin encabezado o con firma de otro secreto → 401 y nada guardado")]
    public async Task Sin_firma_o_con_firma_ajena_da_401_y_no_guarda()
    {
        var json = Notificacion("wamid.1", Texto("hola"));
        var bytes = Encoding.UTF8.GetBytes(json);

        var sinEncabezado = await PostAsync(json, sinFirma: true);
        var ajena = await PostAsync(json, Firmar(bytes, "otro-secreto"));
        var malFormada = await PostAsync(json, "sha256=xyz");

        Assert.Equal(HttpStatusCode.Unauthorized, sinEncabezado.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, ajena.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, malFormada.StatusCode);
        Assert.Empty(Almacen.Bandeja);
    }

    [Fact(DisplayName = "023/RF-02: el mismo JSON reformateado con la firma original → 401")]
    public async Task Json_reformateado_con_la_firma_original_da_401()
    {
        var original = Notificacion("wamid.1", Texto("hola"));
        var firmaOriginal = Firmar(Encoding.UTF8.GetBytes(original));
        // Mismo contenido, otros espacios: los bytes cambian y la firma ya no corresponde.
        var reformateado = JsonSerializer.Serialize(
            JsonDocument.Parse(original).RootElement, new JsonSerializerOptions { WriteIndented = true });
        Assert.NotEqual(original, reformateado);

        var respuesta = await PostAsync(reformateado, firmaOriginal);

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
        Assert.Empty(Almacen.Bandeja);
        // Y el original sigue siendo válido.
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(original, firmaOriginal)).StatusCode);
        Assert.Single(Almacen.Bandeja);
    }

    [Fact(DisplayName = "023/RF-02: un cuerpo de más de 1 MB → 413")]
    public async Task Cuerpo_de_mas_de_un_mega_da_413()
    {
        var grande = new string('a', 1024 * 1024 + 1);

        var respuesta = await PostAsync(grande);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, respuesta.StatusCode);
        Assert.Empty(Almacen.Bandeja);
    }

    [Fact(DisplayName = "023/RF-03: una notificación firmada se guarda y responde 200 antes de procesarse (la bandeja queda Pendiente)")]
    public async Task Notificacion_firmada_se_guarda_y_queda_pendiente()
    {
        var respuesta = await PostAsync(Notificacion("wamid.1", Texto("hola")));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(string.Empty, await respuesta.Content.ReadAsStringAsync());
        var guardado = Assert.Single(Almacen.Bandeja);
        Assert.Equal(EstadoMensajeEntrante.Pendiente, guardado.Estado);
        Assert.Equal(Telefono, guardado.Telefono);
        Assert.Equal(_sucursal.Id, guardado.SucursalId);
        Assert.Empty(Almacen.Buzon);
    }

    [Fact(DisplayName = "023/RF-03: statuses sólo → 200 sin guardar")]
    public async Task Solo_statuses_responde_200_sin_guardar()
    {
        const string json = """
            {"object":"whatsapp_business_account","entry":[{"id":"WABA1","changes":[{"field":"messages","value":{
            "messaging_product":"whatsapp","metadata":{"display_phone_number":"15550001111","phone_number_id":"111"},
            "statuses":[{"id":"wamid.9","status":"delivered","timestamp":"1893456000","recipient_id":"5215511112222"}]}}]}]}
            """;

        var respuesta = await PostAsync(json);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Empty(Almacen.Bandeja);
    }

    [Fact(DisplayName = "023/RF-04: el mismo POST dos veces → 200 y un solo mensaje")]
    public async Task El_mismo_post_dos_veces_guarda_un_solo_mensaje()
    {
        var json = Notificacion("wamid.1", Texto("hola"));

        var primera = await PostAsync(json);
        var segunda = await PostAsync(json);

        Assert.Equal(HttpStatusCode.OK, primera.StatusCode);
        Assert.Equal(HttpStatusCode.OK, segunda.StatusCode);
        Assert.Single(Almacen.Bandeja);
    }

    [Fact(DisplayName = "023/RF-03: un JSON mal formado con firma válida → 200, nada guardado y un aviso sin el contenido")]
    public async Task Json_mal_formado_firmado_da_200_sin_guardar()
    {
        var respuesta = await PostAsync("{\"entry\": [ {contenido-secreto-del-cuerpo");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Empty(Almacen.Bandeja);
        string[] entradas;
        lock (_entradasLog)
        {
            entradas = [.. _entradasLog];
        }

        Assert.Contains(entradas, e => e.Contains("JSON mal formado"));
        Assert.DoesNotContain(entradas, e => e.Contains("contenido-secreto-del-cuerpo"));
    }

    [Fact(DisplayName = "023/RF-05: un phone_number_id desconocido → 200, nada guardado y el log no contiene el teléfono")]
    public async Task Phone_number_id_desconocido_da_200_sin_guardar()
    {
        var json = Notificacion("wamid.1", Texto("hola")).Replace($"\"phone_number_id\":\"{PhoneNumberId}\"", "\"phone_number_id\":\"999\"");
        Assert.Contains("\"999\"", json);

        var respuesta = await PostAsync(json);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Empty(Almacen.Bandeja);
        string[] entradas;
        lock (_entradasLog)
        {
            entradas = [.. _entradasLog];
        }

        Assert.Contains(entradas, e => e.Contains("999"));
        Assert.DoesNotContain(entradas, e => e.Contains("5511112222"));
    }

    [Fact(DisplayName = "023/RF-03: si falla al guardar responde 500 para que Meta reintente")]
    public async Task Si_falla_al_guardar_responde_500()
    {
        Almacen.FallarAlGuardarBandeja = true;

        var respuesta = await PostAsync(Notificacion("wamid.1", Texto("hola")));

        Assert.Equal(HttpStatusCode.InternalServerError, respuesta.StatusCode);
    }

    [Fact(DisplayName = "023/RF-08: sin token o sin secreto, GET y POST → 404")]
    public async Task Sin_configuracion_el_webhook_da_404()
    {
        var entornos = new Action<Dictionary<string, string?>>?[]
        {
            null,
            e => e["WHATSAPP_VERIFY_TOKEN"] = FabricaApi.TokenWebhookWhatsApp,
            e => e["WHATSAPP_APP_SECRET"] = FabricaApi.SecretoWebhookWhatsApp,
        };

        foreach (var entorno in entornos)
        {
            using var fabrica = new FabricaApi(entorno);
            using var http = fabrica.CreateClient();
            var bytes = Encoding.UTF8.GetBytes(Notificacion("wamid.1", Texto("hola")));
            using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/whatsapp/webhook") { Content = new ByteArrayContent(bytes) };
            peticion.Headers.TryAddWithoutValidation("X-Hub-Signature-256", Firmar(bytes));

            var get = await http.GetAsync(Url("subscribe", FabricaApi.TokenWebhookWhatsApp, "1"));
            var post = await http.SendAsync(peticion);

            Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, post.StatusCode);
            Assert.Empty(fabrica.WhatsAppAlmacen.Bandeja);
        }
    }

    [Fact(DisplayName = "023/RF-25: con modo de pruebas, tras procesar la vuelta, la consulta devuelve la bienvenida y la lista")]
    public async Task De_punta_a_punta_la_consulta_devuelve_la_bienvenida_y_la_lista()
    {
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(Notificacion("wamid.1", Texto("hola")))).StatusCode);
        Assert.Equal(1, await Procesador().ProcesarVueltaAsync(CancellationToken.None));

        var respuesta = await _http.GetAsync($"/api/pruebas/whatsapp/mensajes?telefono={Uri.EscapeDataString(Telefono)}");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var mensajes = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync()).RootElement;
        var primero = mensajes[0];
        Assert.Equal("list", primero.GetProperty("tipo").GetString());
        var contenido = primero.GetProperty("contenido");
        Assert.Equal(JsonValueKind.Object, contenido.ValueKind);
        Assert.Contains("Bienvenido a Resto A · Centro.", contenido.GetProperty("interactive").GetProperty("body").GetProperty("text").GetString());
        Assert.Contains("Antojitos", contenido.GetRawText());
        Assert.True(primero.TryGetProperty("fecha", out _));
    }

    [Fact(DisplayName = "023/RNF-01: tras recibir y procesar un mensaje, el log no contiene el teléfono completo ni el texto")]
    public async Task El_log_no_contiene_telefono_ni_texto()
    {
        await PostAsync(Notificacion("wamid.1", Texto(TextoCliente)));
        await Procesador().ProcesarVueltaAsync(CancellationToken.None);
        await PostAsync(Notificacion("wamid.2", Texto("baja")));
        await Procesador().ProcesarVueltaAsync(CancellationToken.None);

        string[] entradas;
        lock (_entradasLog)
        {
            entradas = [.. _entradasLog];
        }

        Assert.NotEmpty(entradas);
        foreach (var entrada in entradas)
        {
            Assert.DoesNotContain("5511112222", entrada);
            Assert.DoesNotContain(TextoCliente, entrada, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("ya no te enviaremos", entrada, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact(DisplayName = "023/RNF-03: cambiar el precio de un platillo en el repositorio se refleja en la siguiente respuesta")]
    public async Task El_cambio_de_precio_se_refleja_en_la_siguiente_respuesta()
    {
        async Task<string> PedirCategoriaAsync(string id)
        {
            await PostAsync(Notificacion(id, RespuestaLista($"cat:{_categoria.Id:N}")));
            await Procesador().ProcesarVueltaAsync(CancellationToken.None);
            return Almacen.Buzon.Where(m => m.Telefono == Telefono).OrderBy(m => m.CreadoEn).Last().Contenido;
        }

        var antes = await PedirCategoriaAsync("wamid.1");
        _variante.Editar(new DatosVariante("Regular", 75m, null));
        var despues = await PedirCategoriaAsync("wamid.2");

        Assert.Contains("$50.00", antes);
        Assert.DoesNotContain("$75.00", antes);
        Assert.Contains("$75.00", despues);
        Assert.DoesNotContain("$50.00", despues);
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
