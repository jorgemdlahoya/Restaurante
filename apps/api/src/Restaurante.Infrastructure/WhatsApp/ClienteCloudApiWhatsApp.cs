using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Restaurante.Infrastructure.WhatsApp;

/// <summary>
/// Cliente HTTP de la Cloud API de WhatsApp (excepción del Art. 8: una instancia reutilizable de <see cref="HttpClient"/>).
/// No registra nada: los llamadores registran el fallo. El token sólo viaja en el encabezado de cada petición.
/// </summary>
public sealed class ClienteCloudApiWhatsApp(HttpClient http, string token)
{
    public const string Version = "v23.0";

    private static readonly ResultadoEnvioCloud FalloSinCodigo = new(false, null);

    /// <summary>
    /// El <see cref="HttpClient"/> de producción: 10 segundos de espera, validación TLS por defecto y conexiones
    /// renovadas cada 5 minutos para que la instancia única vea los cambios de DNS.
    /// </summary>
    public static HttpClient CrearHttpClient() =>
        new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
        {
            Timeout = TimeSpan.FromSeconds(10),
        };

    /// <summary>
    /// Envía el mensaje ya serializado. Un rechazo, un error de red o el tiempo agotado son un resultado fallido; sólo
    /// se lanza <see cref="OperationCanceledException"/> si la cancelación se pidió en <paramref name="ct"/>.
    /// </summary>
    public async Task<ResultadoEnvioCloud> EnviarAsync(string phoneNumberId, string cuerpoJson, CancellationToken ct)
    {
        using var peticion = new HttpRequestMessage(HttpMethod.Post,
            $"https://graph.facebook.com/{Version}/{phoneNumberId}/messages")
        {
            Content = new StringContent(cuerpoJson, Encoding.UTF8, "application/json")
        };
        peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        try
        {
            using var respuesta = await http.SendAsync(peticion, ct);
            return Interpretar(respuesta.IsSuccessStatusCode, await respuesta.Content.ReadAsStringAsync(ct));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return FalloSinCodigo;
        }
        catch (HttpRequestException)
        {
            return FalloSinCodigo;
        }
    }

    private static ResultadoEnvioCloud Interpretar(bool estadoExitoso, string cuerpo)
    {
        try
        {
            using var documento = JsonDocument.Parse(cuerpo);
            var raiz = documento.RootElement;

            return estadoExitoso
                ? new ResultadoEnvioCloud(TieneIdDeMensaje(raiz), null)
                : new ResultadoEnvioCloud(false, CodigoDeError(raiz));
        }
        catch (JsonException)
        {
            return FalloSinCodigo;
        }
    }

    private static bool TieneIdDeMensaje(JsonElement raiz) =>
        Propiedad(raiz, "messages") is { ValueKind: JsonValueKind.Array } mensajes
        && mensajes.GetArrayLength() > 0
        && Propiedad(mensajes[0], "id") is { ValueKind: JsonValueKind.String } id
        && !string.IsNullOrEmpty(id.GetString());

    private static int? CodigoDeError(JsonElement raiz) =>
        Propiedad(raiz, "error") is { } error
        && Propiedad(error, "code") is { ValueKind: JsonValueKind.Number } codigo
        && codigo.TryGetInt32(out var valor)
            ? valor
            : null;

    private static JsonElement? Propiedad(JsonElement elemento, string nombre) =>
        elemento.ValueKind == JsonValueKind.Object && elemento.TryGetProperty(nombre, out var valor) ? valor : null;
}
