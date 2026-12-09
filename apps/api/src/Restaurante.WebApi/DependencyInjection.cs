using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Restaurante.Application.Abstracciones;
using Restaurante.Infrastructure.Persistencia;
using Restaurante.Infrastructure.Seguridad;
using Restaurante.WebApi.Directorio;
using Restaurante.WebApi.Filtros;
using Restaurante.WebApi.Seguridad;
using Restaurante.WebApi.Servicios;

namespace Restaurante.WebApi;

public static class DependencyInjection
{
    public const string PoliticaCors = "OrigenesPermitidos";
    public const string NombreSaludBase = "base-de-datos";

    public static IServiceCollection AddWebApiServices(
        this IServiceCollection services, string claveJwt, IReadOnlyList<string> origenesCors)
    {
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
            });

        return services;
    }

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
            // Sin requisito global: lo añade sólo a las acciones con [RequiereRol].
            o.OperationFilter<RequisitoBearerOperationFilter>();
        });

        return services;
    }
}
