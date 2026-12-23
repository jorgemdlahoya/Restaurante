using Restaurante.WebApi.Configuracion;

namespace Restaurante.WebApi.Tests.Configuracion;

public class ConfiguracionEntornoTests
{
    private const string ClaveValida = "0123456789abcdef0123456789abcdef";

    private static Dictionary<string, string?> EntornoValido() => new()
    {
        ["DB_CONNECTION_STRING"] = "Host=db;Database=restaurante;Password=secreto-db",
        ["JWT_SIGNING_KEY"] = ClaveValida,
        ["CORS_ALLOWED_ORIGINS"] = "http://localhost:5173",
    };

    [Theory(DisplayName = "001/RF-22: falta una variable obligatoria")]
    [InlineData("DB_CONNECTION_STRING")]
    [InlineData("JWT_SIGNING_KEY")]
    [InlineData("CORS_ALLOWED_ORIGINS")]
    public void Falta_una_variable_obligatoria(string variable)
    {
        var entorno = EntornoValido();
        entorno.Remove(variable);

        var resultado = ConfiguracionEntorno.Cargar(entorno);

        Assert.False(resultado.EsValida);
        Assert.Contains(resultado.Errores, e => e.Contains(variable));
    }

    [Fact(DisplayName = "014/RF-01: AVISOS_PRIVACIDAD_DIR es opcional y por defecto es 'avisos' junto a la aplicación")]
    public void Carpeta_de_avisos_es_opcional()
    {
        var resultado = ConfiguracionEntorno.Cargar(EntornoValido());

        Assert.True(resultado.EsValida);
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "avisos"), resultado.CarpetaAvisosPrivacidad);
    }

    [Fact(DisplayName = "014/RF-01: AVISOS_PRIVACIDAD_DIR define la carpeta de avisos")]
    public void Carpeta_de_avisos_desde_el_entorno()
    {
        var entorno = EntornoValido();
        entorno["AVISOS_PRIVACIDAD_DIR"] = "/app/avisos";

        var resultado = ConfiguracionEntorno.Cargar(entorno);

        Assert.True(resultado.EsValida);
        Assert.Equal("/app/avisos", resultado.CarpetaAvisosPrivacidad);
    }

    [Fact(DisplayName = "001/RF-22: clave JWT corta")]
    public void Clave_jwt_corta()
    {
        var entorno = EntornoValido();
        entorno["JWT_SIGNING_KEY"] = new string('k', 31);

        var resultado = ConfiguracionEntorno.Cargar(entorno);

        Assert.False(resultado.EsValida);
        Assert.Contains(resultado.Errores, e => e.Contains("JWT_SIGNING_KEY") && e.Contains("32"));
    }

    [Fact(DisplayName = "001/RF-22: los errores no muestran valores")]
    public void Los_errores_no_muestran_valores()
    {
        var entorno = EntornoValido();
        entorno["JWT_SIGNING_KEY"] = "clave-corta-secreta";
        entorno.Remove("CORS_ALLOWED_ORIGINS");

        var resultado = ConfiguracionEntorno.Cargar(entorno);

        Assert.False(resultado.EsValida);
        Assert.DoesNotContain(resultado.Errores, e => e.Contains("clave-corta-secreta"));
        Assert.DoesNotContain(resultado.Errores, e => e.Contains("secreto-db"));
    }

    [Theory(DisplayName = "001/RF-22: orígenes CORS inválidos se rechazan sin mostrar el valor")]
    [InlineData("*")]
    [InlineData("http://a,*")]
    [InlineData(",")]
    [InlineData(" , ")]
    [InlineData("localhost:5173")]
    [InlineData("ftp://a.com")]
    [InlineData("not a url")]
    [InlineData("http://a.com/ruta")]
    [InlineData("http://a.com?x=1")]
    [InlineData("http://a.com/")]
    public void Origenes_cors_invalidos(string valor)
    {
        var entorno = EntornoValido();
        entorno["CORS_ALLOWED_ORIGINS"] = valor;

        var resultado = ConfiguracionEntorno.Cargar(entorno);

        Assert.False(resultado.EsValida);
        Assert.Contains(resultado.Errores, e => e.Contains("CORS_ALLOWED_ORIGINS"));
        Assert.DoesNotContain(resultado.Errores, e => e.Contains(valor.Trim(' ', ',')) && valor.Trim(' ', ',').Length > 1);
    }

    [Fact(DisplayName = "001/RF-22: lista válida de orígenes https con puerto se acepta")]
    public void Origenes_cors_validos_con_puerto_y_https()
    {
        var entorno = EntornoValido();
        entorno["CORS_ALLOWED_ORIGINS"] = "https://app.example.com, http://localhost:5173";

        var resultado = ConfiguracionEntorno.Cargar(entorno);

        Assert.True(resultado.EsValida);
        Assert.Equal(["https://app.example.com", "http://localhost:5173"], resultado.OrigenesCors);
    }

    [Fact(DisplayName = "001/RF-22: orígenes CORS separados por comas")]
    public void Origenes_cors_separados_por_comas()
    {
        var entorno = EntornoValido();
        entorno["CORS_ALLOWED_ORIGINS"] = "http://a, http://b";

        var resultado = ConfiguracionEntorno.Cargar(entorno);

        Assert.True(resultado.EsValida);
        Assert.Equal(["http://a", "http://b"], resultado.OrigenesCors);
    }

    [Fact(DisplayName = "023/RF-08: WEB_PUBLIC_URL ausente usa el primer origen CORS")]
    public void Url_web_publica_ausente_usa_el_primer_origen_cors()
    {
        var entorno = EntornoValido();
        entorno["CORS_ALLOWED_ORIGINS"] = "https://app.example.com, http://localhost:5173";

        var resultado = ConfiguracionEntorno.Cargar(entorno);

        Assert.True(resultado.EsValida);
        Assert.Equal("https://app.example.com", resultado.UrlWebPublica);
    }

    [Theory(DisplayName = "023/RF-08: WEB_PUBLIC_URL tiene prioridad sobre el origen CORS y se guarda sin barra final")]
    [InlineData("https://menu.example.com", "https://menu.example.com")]
    [InlineData("https://menu.example.com/", "https://menu.example.com")]
    [InlineData("  http://localhost:8080  ", "http://localhost:8080")]
    public void Url_web_publica_tiene_prioridad(string valor, string esperado)
    {
        var entorno = EntornoValido();
        entorno["WEB_PUBLIC_URL"] = valor;

        var resultado = ConfiguracionEntorno.Cargar(entorno);

        Assert.True(resultado.EsValida);
        Assert.Equal(esperado, resultado.UrlWebPublica);
    }

    [Theory(DisplayName = "023/RF-08: WEB_PUBLIC_URL inválida invalida la configuración sin mostrar el valor")]
    [InlineData("menu.example.com")]
    [InlineData("/ruta")]
    [InlineData("ftp://menu.example.com")]
    [InlineData("not a url")]
    [InlineData("https://menu.example.com?x=secreto")]
    [InlineData("https://menu.example.com/#frag")]
    [InlineData("https://usuario:secreto@menu.example.com")]
    [InlineData("https://secreto@menu.example.com")]
    public void Url_web_publica_invalida(string valor)
    {
        var entorno = EntornoValido();
        entorno["WEB_PUBLIC_URL"] = valor;

        var resultado = ConfiguracionEntorno.Cargar(entorno);

        Assert.False(resultado.EsValida);
        Assert.Contains(resultado.Errores, e => e.Contains("WEB_PUBLIC_URL"));
        Assert.DoesNotContain(resultado.Errores, e => e.Contains("secreto") || e.Contains(valor));
    }

    [Fact(DisplayName = "023/RF-08: WEB_PUBLIC_URL en blanco se trata como ausente")]
    public void Url_web_publica_en_blanco_es_ausente()
    {
        var entorno = EntornoValido();
        entorno["WEB_PUBLIC_URL"] = "   ";

        var resultado = ConfiguracionEntorno.Cargar(entorno);

        Assert.True(resultado.EsValida);
        Assert.Equal("http://localhost:5173", resultado.UrlWebPublica);
    }

    [Fact(DisplayName = "023/RF-08: el token y el secreto del webhook son opcionales y se recortan")]
    public void Token_y_secreto_del_webhook_son_opcionales()
    {
        var sin = ConfiguracionEntorno.Cargar(EntornoValido());
        var entorno = EntornoValido();
        entorno["WHATSAPP_VERIFY_TOKEN"] = "  token-x ";
        entorno["WHATSAPP_APP_SECRET"] = "   ";

        var con = ConfiguracionEntorno.Cargar(entorno);

        Assert.True(sin.EsValida);
        Assert.Null(sin.TokenVerificacionWhatsApp);
        Assert.Null(sin.SecretoAppWhatsApp);
        Assert.True(con.EsValida);
        Assert.Equal("token-x", con.TokenVerificacionWhatsApp);
        Assert.Null(con.SecretoAppWhatsApp);
    }

    [Fact(DisplayName = "031/RF-10: ConfiguracionEntorno lee WHATSAPP_ACCESS_TOKEN y lo deja en null si falta")]
    public void Token_de_acceso_de_whatsapp_es_opcional()
    {
        var sin = ConfiguracionEntorno.Cargar(EntornoValido());
        var entorno = EntornoValido();
        entorno["WHATSAPP_ACCESS_TOKEN"] = "  token-de-acceso\n";
        var con = ConfiguracionEntorno.Cargar(entorno);
        entorno["WHATSAPP_ACCESS_TOKEN"] = "   ";
        var vacio = ConfiguracionEntorno.Cargar(entorno);

        Assert.True(sin.EsValida);
        Assert.Null(sin.TokenAccesoWhatsApp);
        Assert.True(con.EsValida);
        Assert.Equal("token-de-acceso", con.TokenAccesoWhatsApp);
        Assert.True(vacio.EsValida);
        Assert.Null(vacio.TokenAccesoWhatsApp);
        Assert.Equal("WHATSAPP_ACCESS_TOKEN", ConfiguracionEntorno.VariableTokenAccesoWhatsApp);
    }

    [Fact(DisplayName = "023/RF-08: los nombres de las variables del webhook son los documentados")]
    public void Nombres_de_las_variables_del_webhook()
    {
        Assert.Equal("WHATSAPP_VERIFY_TOKEN", ConfiguracionEntorno.VariableTokenVerificacionWhatsApp);
        Assert.Equal("WHATSAPP_APP_SECRET", ConfiguracionEntorno.VariableSecretoAppWhatsApp);
        Assert.Equal("WEB_PUBLIC_URL", ConfiguracionEntorno.VariableUrlWebPublica);
    }
}
