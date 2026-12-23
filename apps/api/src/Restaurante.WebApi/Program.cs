using System.Collections;
using Restaurante.Application;
using Restaurante.Application.Features.Pedidos.Verificacion;
using Restaurante.Application.Features.WhatsApp.Bot;
using Restaurante.Application.Features.WhatsApp.Recepcion;
using Restaurante.Infrastructure;
using Restaurante.WebApi;
using Restaurante.WebApi.Arranque;
using Restaurante.WebApi.Configuracion;
using Restaurante.WebApi.Seguridad;
using Restaurante.WebApi.TiempoReal;

// 1. Configuración desde el entorno; si es inválida no se construye la API.
var entorno = Environment.GetEnvironmentVariables()
    .Cast<DictionaryEntry>()
    .ToDictionary(e => (string)e.Key, e => (string?)e.Value);

var configuracion = ConfiguracionEntorno.Cargar(entorno);
if (!configuracion.EsValida)
{
    using var fabricaLogs = LoggerFactory.Create(b => b.AddSimpleConsole());
    var logArranque = fabricaLogs.CreateLogger("Arranque");
    foreach (var error in configuracion.Errores)
    {
        logArranque.LogCritical("Configuración inválida: {Error}", error);
    }

    return 1;
}

// 2. Construcción del host.
var builder = WebApplication.CreateBuilder(args);
builder.Services
    // URL pública de la web para el aviso de privacidad del bot de WhatsApp (023): WEB_PUBLIC_URL o, si falta,
    // el primer origen de CORS (ya resuelto en la configuración).
    .AddApplicationServices(
        new OpcionesVerificacion(configuracion.ModoPruebasWhatsApp),
        new OpcionesWhatsApp(configuracion.UrlWebPublica))
    .AddInfrastructureServices(
        configuracion.CadenaConexion, configuracion.ClaveJwt, configuracion.CarpetaAvisosPrivacidad,
        configuracion.TokenAccesoWhatsApp)
    .AddWebApiServices(
        configuracion.ClaveJwt,
        configuracion.OrigenesCors,
        new OpcionesWebhookWhatsApp(configuracion.TokenVerificacionWhatsApp, configuracion.SecretoAppWhatsApp));

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddSwaggerConBearer();
}

var app = builder.Build();

// Aviso de arranque (023/RF-08): sólo nombres de variables, nunca sus valores.
if (string.IsNullOrWhiteSpace(configuracion.TokenVerificacionWhatsApp)
    || string.IsNullOrWhiteSpace(configuracion.SecretoAppWhatsApp))
{
    app.Logger.LogWarning(
        "El webhook de WhatsApp está desactivado (responde 404): define {Token} y {Secreto} para activarlo.",
        ConfiguracionEntorno.VariableTokenVerificacionWhatsApp,
        ConfiguracionEntorno.VariableSecretoAppWhatsApp);
}

// 031/RF-10: deja constancia del modo de envío, sin el token.
app.Logger.LogInformation(
    "Envío de WhatsApp: {Modo}", configuracion.TokenAccesoWhatsApp is null ? "simulado" : "real (Cloud API)");

if (configuracion.ModoPruebasWhatsApp)
{
    app.Logger.LogWarning(
        "{Variable}=true expone el buzón simulado de WhatsApp sin autenticación; sólo para QA/staging.",
        ConfiguracionEntorno.VariableModoPruebasWhatsApp);
}

// Primeros del pipeline: convierten en problem+json las excepciones de middleware y las respuestas
// de error sin cuerpo (404 de ruta, 405, 415). Las respuestas de MVC conservan su forma.
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(o => o.SwaggerEndpoint("/swagger/v1/swagger.json", "Restaurante API v1"));
}

app.UseCors(Restaurante.WebApi.DependencyInjection.PoliticaCors);
app.UseAuthentication();
// Tras la autenticación y antes del restaurante (también en /api/plataforma): el usuario del token debe existir,
// estar activo y conservar el sello de sesión; si no, 401 "Sesión no válida" (004/RF-13, RF-14).
app.UseMiddleware<MiddlewareSesionUsuario>();
// Tras la autenticación: decide el restaurante de la petición (slug de la ruta o token) antes de los controllers.
app.UseMiddleware<MiddlewareContextoRestaurante>();
// Tras el restaurante: en /api/r/{slug}/s/{sucursal}… fija la sucursal (dentro de ese restaurante) o responde 404.
app.UseMiddleware<MiddlewareContextoSucursal>();
// Tras los contextos (una sucursal ajena ya respondió 404): aplica el [Authorize] del TableroHub (401/403).
app.UseAuthorization();
app.MapControllers();
// Avisos en tiempo real del tablero de la sucursal (017/RF-18); el token también en ?access_token= (RNF-02).
app.MapHub<TableroHub>(TableroHub.Ruta);
// Avisos a los teléfonos de impresión (021/RF-19); se autentican con el código en la cabecera X-Codigo-Dispositivo.
app.MapHub<ImpresionHub>(ImpresionHub.Ruta);
app.MapHealthChecks("/health"); // anónimo (RF-07): no es una acción de controller.

// 3. Migraciones (opcionales) y administrador inicial.
var arranqueOk = await SecuenciaArranque.EjecutarAsync(
    app.Services,
    entorno,
    configuracion.AplicarMigraciones,
    app.Logger,
    app.Lifetime.ApplicationStopping);
if (!arranqueOk)
{
    return 1;
}

// 4. Servir peticiones.
await app.RunAsync();
return 0;

/// <summary>Visible para <c>WebApplicationFactory&lt;Program&gt;</c> en las pruebas.</summary>
public partial class Program;
