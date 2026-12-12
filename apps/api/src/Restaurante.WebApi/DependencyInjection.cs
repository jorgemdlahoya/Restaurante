using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Recepcion;
using Restaurante.Infrastructure.Persistencia;
using Restaurante.Infrastructure.Seguridad;
using Restaurante.Infrastructure.WhatsApp;
using Restaurante.WebApi.Directorio;
using Restaurante.WebApi.Filtros;
using Restaurante.WebApi.Seguridad;
using Restaurante.WebApi.Servicios;
using Restaurante.WebApi.TiempoReal;

namespace Restaurante.WebApi;

public static partial class DependencyInjection
{
    public const string PoliticaCors = "OrigenesPermitidos";
    public const string NombreSaludBase = "base-de-datos";

    public static IServiceCollection AddWebApiServices(
        this IServiceCollection services,
        string claveJwt,
        IReadOnlyList<string> origenesCors,
        OpcionesWebhookWhatsApp? webhookWhatsApp = null)
    {
        // Webhook de WhatsApp (023/RF-08): sin token y secreto no existe (404). La firma se verifica con el secreto.
        var opcionesWebhook = webhookWhatsApp ?? new OpcionesWebhookWhatsApp(null, null);
        services.AddSingleton(opcionesWebhook);
        services.AddSingleton<IVerificadorFirmaWhatsApp, VerificadorFirmaWhatsApp>();

        // Art. 1.4: sólo los orígenes de CORS_ALLOWED_ORIGINS; nunca AllowAnyOrigin.
        services.AddCors(o => o.AddPolicy(PoliticaCors, p => p
            .WithOrigins(origenesCors.ToArray())
            .AllowAnyHeader()
            .AllowAnyMethod()));

        services.AddHealthChecks().AddDbContextCheck<RestauranteDbContext>(NombreSaludBase);

        services.AddControllers(o => o.Filters.Add<FiltroExcepciones>())
            .ConfigureApiBehaviorOptions(o => o.InvalidModelStateResponseFactory = contexto =>
                RespuestasProblema.Validacion(
                    contexto.ModelState,
                    // Los parámetros de consulta de la acción conservan su nombre como clave del error.
                    contexto.ActionDescriptor.Parameters
                        .Where(p => p.BindingInfo?.BindingSource == BindingSource.Query)
                        .Select(p => p.Name)
                        .ToHashSet(StringComparer.Ordinal)));
        // Errores fuera de MVC (ruta/método/contenido, excepciones de middleware): problem+json en español.
        services.AddProblemDetails(o => o.CustomizeProblemDetails = RespuestasProblema.Personalizar);
        services.AddHttpContextAccessor();
        // Usuario de la petición: lo fija MiddlewareSesionUsuario con los datos de base de datos (004/RF-13).
        services.AddScoped<UsuarioActual>();
        services.AddScoped<IUsuarioActual>(sp => sp.GetRequiredService<UsuarioActual>());
        // Contexto de restaurante por petición: lo fija MiddlewareContextoRestaurante y lo leen el filtro de EF y los handlers.
        services.AddScoped<ContextoRestaurante>();
        services.AddScoped<IContextoRestaurante>(sp => sp.GetRequiredService<ContextoRestaurante>());
        // Contexto de sucursal por petición: lo fija MiddlewareContextoSucursal (rutas /api/r/{slug}/s/{sucursal}…).
        services.AddScoped<ContextoSucursal>();
        services.AddScoped<IContextoSucursal>(sp => sp.GetRequiredService<ContextoSucursal>());
        // Estado de atención por sucursal para el directorio público: evalúa en un ámbito hijo por sucursal (008/RF-02).
        services.AddScoped<IEstadoAtencionPorSucursal, EstadoAtencionPorSucursal>();
        // Expira cada 60 s los pedidos web sin confirmar a los 15 minutos (016/RF-12); un ámbito de DI por vuelta.
        services.AddHostedService<ServicioExpiracionPedidos>();
        // Atiende cada 2 s la bandeja de entrada de WhatsApp y purga el buzón simulado (023/RF-07, RF-26).
        services.AddSingleton<ProcesadorBandejaWhatsApp>();
        services.AddHostedService<ServicioBandejaWhatsApp>();
        // Avisos en tiempo real de los tableros (017/RF-18): TableroHub + notificador que nunca lanza (RF-20).
        services.AddSignalR();
        services.AddSingleton<INotificadorTablero, NotificadorTableroSignalR>();
        // Avisos a los teléfonos de impresión (021/RF-19): ImpresionHub + notificador que nunca lanza (RF-20).
        services.AddSingleton<INotificadorImpresion, NotificadorImpresionSignalR>();
        // [Authorize] del hub y de la cola del teléfono (ImpresionController, esquema Dispositivo); los demás controllers
        // siguen con [RequiereRol].
        services.AddAuthorization();
        // Impresora autenticada con su código de vinculación (021/RF-13): la leen los handlers de la cola del teléfono.
        services.AddScoped<IDispositivoActual, DispositivoActual>();

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.MapInboundClaims = false;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(claveJwt)),
                    ValidateIssuer = true,
                    ValidIssuer = EmisorTokensJwt.Emisor,
                    ValidateAudience = true,
                    ValidAudience = EmisorTokensJwt.Audiencia,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero,
                    RoleClaimType = "role",
                    NameClaimType = "unique_name",
                };
                // El cliente de SignalR del navegador no puede poner cabeceras en el WebSocket: manda el token en
                // ?access_token=. Sólo se acepta en la ruta del hub (y su /negotiate), nunca en el resto (RNF-02).
                o.Events = new JwtBearerEvents
                {
                    OnMessageReceived = contexto =>
                    {
                        var token = contexto.Request.Query["access_token"];
                        if (!string.IsNullOrEmpty(token) && EsRutaDelHub(contexto.Request.Path))
                        {
                            contexto.Token = token;
                        }

                        return Task.CompletedTask;
                    },
                };
            })
            // Código de vinculación del teléfono (021/RF-13). No es el esquema por defecto: sólo lo evalúan los
            // endpoints que lo piden en [Authorize(AuthenticationSchemes = "Dispositivo")].
            .AddScheme<AuthenticationSchemeOptions, AutenticacionDispositivo>(AutenticacionDispositivo.Esquema, null);

        return services;
    }

    /// <summary>
    /// <c>true</c> si la ruta es la del <see cref="TableroHub"/> (<c>/api/r/{slug}/s/{sucursal}/tablero/tiempo-real</c>)
    /// o una de sus subrutas de transporte (<c>/negotiate</c>).
    /// </summary>
    internal static bool EsRutaDelHub(PathString ruta) => RutaHub().IsMatch(ruta.Value ?? string.Empty);

    [GeneratedRegex("^/api/r/[^/]+/s/[^/]+/tablero/tiempo-real(/negotiate)?/?$", RegexOptions.IgnoreCase)]
    private static partial Regex RutaHub();

    /// <summary>Swagger con el esquema Bearer. Sólo se invoca en el entorno Development (RF-25).</summary>
    public static IServiceCollection AddSwaggerConBearer(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(o =>
        {
            o.SwaggerDoc("v1", new OpenApiInfo { Title = "Restaurante API", Version = "v1" });
            o.AddSecurityDefinition(RequisitoBearerOperationFilter.EsquemaBearer,new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "Token JWT obtenido en POST /api/r/{slug}/auth/login o /api/plataforma/auth/login.",
            });
            o.AddSecurityDefinition(RequisitoDispositivoOperationFilter.EsquemaDispositivo, new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.ApiKey,
                In = ParameterLocation.Header,
                Name = AutenticacionDispositivo.Cabecera,
                Description = "Código de vinculación de la impresora (app de impresión), mostrado al crearla o regenerarlo.",
            });
            // Sin requisito global: lo añade sólo a las acciones con [RequiereRol] o con el esquema Dispositivo.
            o.OperationFilter<RequisitoBearerOperationFilter>();
            o.OperationFilter<RequisitoDispositivoOperationFilter>();
        });

        return services;
    }
}
