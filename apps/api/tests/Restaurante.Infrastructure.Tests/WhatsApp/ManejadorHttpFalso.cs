using System.Net;
using System.Text;

namespace Restaurante.Infrastructure.Tests.WhatsApp;

/// <summary>
/// Manejador HTTP falso: ninguna prueba sale a la red (031/RNF-04). Guarda la última petición y su cuerpo y devuelve
/// la respuesta configurada o lanza la excepción configurada. Sin configurar, responde 200 con un mensaje aceptado.
/// </summary>
public sealed class ManejadorHttpFalso : HttpMessageHandler
{
    public const string CuerpoAceptado = """{"messaging_product":"whatsapp","messages":[{"id":"wamid.PRUEBA"}]}""";

    private HttpStatusCode _estado = HttpStatusCode.OK;
    private string _cuerpoRespuesta = CuerpoAceptado;
    private Exception? _excepcion;

    /// <summary>Número de peticiones recibidas, incluidas las que terminan en excepción.</summary>
    public int Peticiones { get; private set; }

    /// <summary>Última petición: método, URI y encabezados. El cuerpo se lee de <see cref="UltimoCuerpo"/>.</summary>
    public HttpRequestMessage? UltimaPeticion { get; private set; }

    /// <summary>Cuerpo de la última petición, leído antes de que el cliente la libere.</summary>
    public string? UltimoCuerpo { get; private set; }

    public void Responder(HttpStatusCode estado, string cuerpo)
    {
        _estado = estado;
        _cuerpoRespuesta = cuerpo;
        _excepcion = null;
    }

    public void Lanzar(Exception excepcion) => _excepcion = excepcion;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Peticiones++;
        UltimaPeticion = request;
        UltimoCuerpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(CancellationToken.None);

        cancellationToken.ThrowIfCancellationRequested();
        if (_excepcion is not null) throw _excepcion;

        return new HttpResponseMessage(_estado)
        {
            Content = new StringContent(_cuerpoRespuesta, Encoding.UTF8, "application/json")
        };
    }
}
