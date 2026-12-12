using System.Text;
using Restaurante.Application.Features.WhatsApp.Recepcion;
using Restaurante.Infrastructure.WhatsApp;

namespace Restaurante.Infrastructure.Tests.WhatsApp;

/// <summary>Verificación de la firma <c>X-Hub-Signature-256</c> del webhook de WhatsApp (023/RF-02).</summary>
public class VerificadorFirmaWhatsAppTests
{
    // Vector conocido de HMAC-SHA256 (Wikipedia): clave "key", mensaje "The quick brown fox jumps over the lazy dog".
    private const string Secreto = "key";
    private const string Mensaje = "The quick brown fox jumps over the lazy dog";
    private const string FirmaCorrecta = "sha256=f7bc83f430538424b13298e6aa6fb143ef4d59a14946175997479dbc2d1a3cd8";

    private static VerificadorFirmaWhatsApp Crear(string? secreto = Secreto) =>
        new(new OpcionesWebhookWhatsApp("token", secreto));

    private static byte[] Cuerpo(string texto) => Encoding.UTF8.GetBytes(texto);

    [Fact(DisplayName = "023/RF-02: el verificador acepta la firma de un vector conocido")]
    public void Acepta_la_firma_de_un_vector_conocido()
    {
        Assert.True(Crear().EsValida(Cuerpo(Mensaje), FirmaCorrecta));
    }

    [Theory(DisplayName = "023/RF-02: el verificador rechaza encabezado nulo, vacío o mal formado")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("sha256=")]
    [InlineData("sha1=f7bc83f430538424b13298e6aa6fb143ef4d59a14946175997479dbc2d1a3cd8")]
    [InlineData("f7bc83f430538424b13298e6aa6fb143ef4d59a14946175997479dbc2d1a3cd8")]
    [InlineData("sha256=zzbc83f430538424b13298e6aa6fb143ef4d59a14946175997479dbc2d1a3cd8")]
    [InlineData("sha256=f7bc83f430538424b13298e6aa6fb143ef4d59a14946175997479dbc2d1a3cd")]
    public void Rechaza_encabezados_invalidos(string? encabezado)
    {
        Assert.False(Crear().EsValida(Cuerpo(Mensaje), encabezado));
    }

    [Fact(DisplayName = "023/RF-02: el verificador rechaza la firma de otro cuerpo o de otro secreto")]
    public void Rechaza_otro_cuerpo_u_otro_secreto()
    {
        Assert.False(Crear().EsValida(Cuerpo(Mensaje + " "), FirmaCorrecta));
        Assert.False(Crear("otro").EsValida(Cuerpo(Mensaje), FirmaCorrecta));
    }

    [Fact(DisplayName = "023/RF-02: sin secreto configurado el verificador rechaza todo")]
    public void Sin_secreto_rechaza_todo()
    {
        Assert.False(Crear(null).EsValida(Cuerpo(Mensaje), FirmaCorrecta));
    }
}
