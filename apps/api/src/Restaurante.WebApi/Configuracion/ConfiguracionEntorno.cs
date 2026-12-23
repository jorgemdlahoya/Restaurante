namespace Restaurante.WebApi.Configuracion;

public static class ConfiguracionEntorno
{
    public const string VariableCadenaConexion = "DB_CONNECTION_STRING";
    public const string VariableClaveJwt = "JWT_SIGNING_KEY";
    public const string VariableOrigenesCors = "CORS_ALLOWED_ORIGINS";
    public const string VariableAplicarMigraciones = "APPLY_MIGRATIONS";
    public const string VariableAvisosPrivacidad = "AVISOS_PRIVACIDAD_DIR";
    public const string VariableModoPruebasWhatsApp = "WHATSAPP_MODO_PRUEBAS";
    public const string VariableTokenVerificacionWhatsApp = "WHATSAPP_VERIFY_TOKEN";
    public const string VariableSecretoAppWhatsApp = "WHATSAPP_APP_SECRET";
    public const string VariableTokenAccesoWhatsApp = "WHATSAPP_ACCESS_TOKEN";
    public const string VariableUrlWebPublica = "WEB_PUBLIC_URL";
    public const int LongitudMinimaClaveJwt = 32;

    public static ResultadoConfiguracion Cargar(IReadOnlyDictionary<string, string?> entorno)
    {
        var errores = new List<string>();

        var cadenaConexion = Obligatoria(entorno, VariableCadenaConexion, errores);
        var claveJwt = Obligatoria(entorno, VariableClaveJwt, errores);
        var origenes = Obligatoria(entorno, VariableOrigenesCors, errores);

        if (claveJwt is not null && claveJwt.Length < LongitudMinimaClaveJwt)
        {
            errores.Add($"{VariableClaveJwt} debe tener al menos {LongitudMinimaClaveJwt} caracteres.");
        }

        var listaOrigenes = origenes is null
            ? []
            : origenes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (origenes is not null)
        {
            ValidarOrigenes(listaOrigenes, errores);
        }

        // Opcional (023/RF-08): URL pública de la web para el aviso de privacidad del bot; si falta, el primer origen de CORS.
        entorno.TryGetValue(VariableUrlWebPublica, out var urlWeb);
        var urlWebPublica = string.IsNullOrWhiteSpace(urlWeb) ? null : urlWeb.Trim();
        if (urlWebPublica is not null && !EsUrlWebValida(urlWebPublica))
        {
            errores.Add($"{VariableUrlWebPublica} debe ser una URL http/https absoluta sin parámetros ni fragmento " +
                        "(p. ej. https://app.ejemplo.com).");
        }

        if (errores.Count > 0)
        {
            return ResultadoConfiguracion.Invalida(errores);
        }

        entorno.TryGetValue(VariableAplicarMigraciones, out var migraciones);
        var aplicarMigraciones = string.Equals(migraciones?.Trim(), "true", StringComparison.OrdinalIgnoreCase);

        // Opcional (014): sin la variable se usa la carpeta `avisos` junto a la aplicación; nunca falla el arranque.
        entorno.TryGetValue(VariableAvisosPrivacidad, out var carpetaAvisos);
        var carpeta = string.IsNullOrWhiteSpace(carpetaAvisos)
            ? Path.Combine(AppContext.BaseDirectory, "avisos")
            : carpetaAvisos.Trim();

        // Opcional (016/RF-04): sólo "true" enciende el modo de pruebas; cualquier otro valor o su ausencia lo apaga.
        entorno.TryGetValue(VariableModoPruebasWhatsApp, out var modoPruebas);
        var modoPruebasWhatsApp = string.Equals(modoPruebas?.Trim(), "true", StringComparison.OrdinalIgnoreCase);

        // Opcionales (023/RF-08): sin ambas el webhook de WhatsApp no existe (404); nunca fallan el arranque.
        var token = Opcional(entorno, VariableTokenVerificacionWhatsApp);
        var secreto = Opcional(entorno, VariableSecretoAppWhatsApp);

        // Opcional y secreto (031/RF-10): con valor el envío de WhatsApp es real; recortado para que un salto de línea
        // no rompa el encabezado Authorization. Nunca se registra.
        var tokenAcceso = Opcional(entorno, VariableTokenAccesoWhatsApp);

        return ResultadoConfiguracion.Valida(
            cadenaConexion!, claveJwt!, listaOrigenes, aplicarMigraciones, carpeta, modoPruebasWhatsApp,
            token, secreto, urlWebPublica?.TrimEnd('/'), tokenAcceso);
    }

    private static string? Opcional(IReadOnlyDictionary<string, string?> entorno, string nombre) =>
        entorno.TryGetValue(nombre, out var valor) && !string.IsNullOrWhiteSpace(valor) ? valor.Trim() : null;

    // Se le añade una ruta (/r/{slug}/aviso-de-privacidad): sólo esquema http(s), host y, si acaso, una ruta base (sin usuario:clave@).
    private static bool EsUrlWebValida(string valor) =>
        Uri.TryCreate(valor, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && !string.IsNullOrEmpty(uri.Host)
        && string.IsNullOrEmpty(uri.UserInfo)
        && string.IsNullOrEmpty(uri.Query)
        && string.IsNullOrEmpty(uri.Fragment)
        && !valor.Contains('?')
        && !valor.Contains('#');

    // Art. 1.4: nunca AllowAnyOrigin. Cada entrada debe ser un origen http(s) absoluto
    // (esquema + host [+ puerto]) sin ruta, query ni barra final. Los errores no incluyen el valor.
    private static void ValidarOrigenes(string[] origenes, List<string> errores)
    {
        if (origenes.Length == 0)
        {
            errores.Add($"{VariableOrigenesCors} no contiene ningún origen.");
            return;
        }

        if (origenes.Contains("*"))
        {
            errores.Add($"{VariableOrigenesCors} no admite el comodín '*'; lista orígenes explícitos.");
        }

        if (origenes.Any(o => o != "*" && !EsOrigenValido(o)))
        {
            errores.Add($"{VariableOrigenesCors} contiene una entrada que no es un origen http/https absoluto " +
                        "sin ruta ni barra final (p. ej. https://app.ejemplo.com).");
        }
    }

    private static bool EsOrigenValido(string valor) =>
        Uri.TryCreate(valor, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && string.Equals(uri.GetLeftPart(UriPartial.Authority), valor, StringComparison.OrdinalIgnoreCase);

    private static string? Obligatoria(
        IReadOnlyDictionary<string, string?> entorno, string nombre, List<string> errores)
    {
        if (entorno.TryGetValue(nombre, out var valor) && !string.IsNullOrWhiteSpace(valor))
        {
            return valor;
        }

        errores.Add($"{nombre} es obligatoria y no está definida.");
        return null;
    }
}
