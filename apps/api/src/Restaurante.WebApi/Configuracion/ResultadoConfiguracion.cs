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
        bool modoPruebasWhatsApp)
    {
        CarpetaAvisosPrivacidad = carpetaAvisosPrivacidad;
        Errores = errores;
        CadenaConexion = cadenaConexion;
        ClaveJwt = claveJwt;
        OrigenesCors = origenesCors;
        AplicarMigraciones = aplicarMigraciones;
        ModoPruebasWhatsApp = modoPruebasWhatsApp;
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

    public static ResultadoConfiguracion Invalida(IReadOnlyList<string> errores) =>
        new(errores, string.Empty, string.Empty, [], false, string.Empty, false);

    public static ResultadoConfiguracion Valida(
        string cadenaConexion,
        string claveJwt,
        IReadOnlyList<string> origenesCors,
        bool aplicarMigraciones,
        string carpetaAvisosPrivacidad,
        bool modoPruebasWhatsApp = false) =>
        new([], cadenaConexion, claveJwt, origenesCors, aplicarMigraciones, carpetaAvisosPrivacidad, modoPruebasWhatsApp);
}
