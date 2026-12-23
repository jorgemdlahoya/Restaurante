namespace Restaurante.WebApi.Configuracion;

public sealed class ResultadoConfiguracion
{
    private ResultadoConfiguracion(
        IReadOnlyList<string> errores,
        string cadenaConexion,
        string claveJwt,
        IReadOnlyList<string> origenesCors,
        bool aplicarMigraciones,
        string carpetaAvisosPrivacidad,
        bool modoPruebasWhatsApp,
        string? tokenVerificacionWhatsApp,
        string? secretoAppWhatsApp,
        string urlWebPublica,
        string? tokenAccesoWhatsApp)
    {
        TokenAccesoWhatsApp = tokenAccesoWhatsApp;
        CarpetaAvisosPrivacidad = carpetaAvisosPrivacidad;
        Errores = errores;
        CadenaConexion = cadenaConexion;
        ClaveJwt = claveJwt;
        OrigenesCors = origenesCors;
        AplicarMigraciones = aplicarMigraciones;
        ModoPruebasWhatsApp = modoPruebasWhatsApp;
        TokenVerificacionWhatsApp = tokenVerificacionWhatsApp;
        SecretoAppWhatsApp = secretoAppWhatsApp;
        UrlWebPublica = urlWebPublica;
    }

    public bool EsValida => Errores.Count == 0;

    public IReadOnlyList<string> Errores { get; }

    public string CadenaConexion { get; }

    public string ClaveJwt { get; }

    public IReadOnlyList<string> OrigenesCors { get; }

    public bool AplicarMigraciones { get; }

    /// <summary>Carpeta de los avisos de privacidad (AVISOS_PRIVACIDAD_DIR, opcional).</summary>
    public string CarpetaAvisosPrivacidad { get; }

    /// <summary>Modo de pruebas de WhatsApp (WHATSAPP_MODO_PRUEBAS, opcional, apagado por defecto; 016/RF-04).</summary>
    public bool ModoPruebasWhatsApp { get; }

    /// <summary>Token de verificación del webhook de WhatsApp (WHATSAPP_VERIFY_TOKEN, opcional; 023/RF-01, RF-08).</summary>
    public string? TokenVerificacionWhatsApp { get; }

    /// <summary>Secreto de la app de Meta que firma el webhook (WHATSAPP_APP_SECRET, opcional; 023/RF-02, RF-08).</summary>
    public string? SecretoAppWhatsApp { get; }

    /// <summary>
    /// Token de acceso a la Cloud API de WhatsApp (WHATSAPP_ACCESS_TOKEN, opcional; 031/RF-10). Es un secreto: nunca se
    /// registra ni se devuelve por el API.
    /// </summary>
    public string? TokenAccesoWhatsApp { get; }

    /// <summary>
    /// URL pública de la web, sin <c>/</c> final (WEB_PUBLIC_URL, opcional; si falta, el primer origen de CORS) para el
    /// aviso de privacidad del bot de WhatsApp (023).
    /// </summary>
    public string UrlWebPublica { get; }

    public static ResultadoConfiguracion Invalida(IReadOnlyList<string> errores) =>
        new(errores, string.Empty, string.Empty, [], false, string.Empty, false, null, null, string.Empty, null);

    public static ResultadoConfiguracion Valida(
        string cadenaConexion,
        string claveJwt,
        IReadOnlyList<string> origenesCors,
        bool aplicarMigraciones,
        string carpetaAvisosPrivacidad,
        bool modoPruebasWhatsApp = false,
        string? tokenVerificacionWhatsApp = null,
        string? secretoAppWhatsApp = null,
        string? urlWebPublica = null,
        string? tokenAccesoWhatsApp = null) =>
        new([], cadenaConexion, claveJwt, origenesCors, aplicarMigraciones, carpetaAvisosPrivacidad, modoPruebasWhatsApp,
            tokenVerificacionWhatsApp, secretoAppWhatsApp, urlWebPublica ?? origenesCors[0], tokenAccesoWhatsApp);
}
