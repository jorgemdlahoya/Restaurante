using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Restaurante.Application.Abstracciones;
using Restaurante.Infrastructure.Arranque;
using Restaurante.Infrastructure.Persistencia;
using Restaurante.Infrastructure.Privacidad;
using Restaurante.Infrastructure.Seguridad;
using Restaurante.Infrastructure.WhatsApp;

namespace Restaurante.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureServices(
        this IServiceCollection services, string cadenaConexion, string claveJwt, string? carpetaAvisosPrivacidad = null,
        string? tokenWhatsApp = null)
    {
        // Reintenta fallos transitorios de PostgreSQL (p. ej. la base aún arrancando). La estrategia de
        // reintento no admite transacciones iniciadas por el usuario salvo dentro de
        // CreateExecutionStrategy().Execute(...); hoy no hay ninguna (SaveChanges ya es atómico).
        services.AddDbContext<RestauranteDbContext>(o =>
            o.UseNpgsql(cadenaConexion, npgsql => npgsql.EnableRetryOnFailure()));
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IUsuarioRepository, UsuarioRepository>();
        services.AddScoped<IRestauranteRepository, RestauranteRepository>();
        services.AddScoped<ISucursalRepository, SucursalRepository>();
        services.AddScoped<ICierreTemporalRepository, CierreTemporalRepository>();
        services.AddScoped<ICategoriaRepository, CategoriaRepository>();
        services.AddScoped<IPlatilloRepository, PlatilloRepository>();
        services.AddScoped<IVarianteRepository, VarianteRepository>();
        services.AddScoped<IGrupoModificadoresRepository, GrupoModificadoresRepository>();
        services.AddScoped<IOpcionModificadorRepository, OpcionModificadorRepository>();
        services.AddScoped<IDisponibilidadRepository, DisponibilidadRepository>();
        services.AddScoped<IPedidoRepository, PedidoRepository>();
        services.AddScoped<IConsentimientoRepository, ConsentimientoRepository>();
        services.AddScoped<IVerificacionPedidoRepository, VerificacionPedidoRepository>();
        services.AddScoped<IDispositivoImpresionRepository, DispositivoImpresionRepository>();
        services.AddScoped<ITrabajoImpresionRepository, TrabajoImpresionRepository>();
        services.AddScoped<IBandejaWhatsAppRepository, BandejaWhatsAppRepository>();
        services.AddScoped<IConversacionWhatsAppRepository, ConversacionWhatsAppRepository>();
        services.AddScoped<ICarritoWhatsAppRepository, CarritoWhatsAppRepository>();
        services.AddScoped<IBajaAvisosRepository, BajaAvisosRepository>();
        services.AddScoped<IBuzonWhatsAppRepository, BuzonWhatsAppRepository>();
        services.AddScoped<AplicadorMigraciones>();
        services.AddScoped<InicializadorAdministrador>();
        services.AddSingleton(new OpcionesAvisosPrivacidad(
            carpetaAvisosPrivacidad ?? Path.Combine(AppContext.BaseDirectory, "avisos")));
        services.AddSingleton<IProveedorAvisoPrivacidad, ProveedorAvisoPrivacidadArchivos>();
        services.AddSingleton<IReloj, Reloj>();
        AgregarEnvioWhatsApp(services, tokenWhatsApp?.Trim());
        services.AddSingleton<IHasherContrasenas, HasherContrasenas>();
        services.AddSingleton<IGeneradorCodigoVinculacion, GeneradorCodigoVinculacion>();
        services.AddSingleton<IEmisorTokens>(sp => new EmisorTokensJwt(claveJwt, sp.GetRequiredService<IReloj>()));
        return services;
    }

    // 031/RF-10: con token el envío es real por la Cloud API; sin él, simulado (aviso al log y bot al buzón).
    private static void AgregarEnvioWhatsApp(IServiceCollection services, string? token)
    {
        if (string.IsNullOrEmpty(token))
        {
            services.AddSingleton<IEnviadorWhatsApp, EnviadorWhatsAppRegistro>();
            // Buzón simulado (023/RF-24): guarda cada mensaje saliente con el JSON de la Cloud API.
            services.AddScoped<IMensajeroWhatsApp, MensajeroWhatsAppBuzon>();
            return;
        }

        // Art. 8: una sola instancia, con su HttpClient reutilizable.
        services.AddSingleton(_ => new ClienteCloudApiWhatsApp(ClienteCloudApiWhatsApp.CrearHttpClient(), token));
        services.AddSingleton<IEnviadorWhatsApp, EnviadorWhatsAppCloud>();
        services.AddScoped<IMensajeroWhatsApp, MensajeroWhatsAppCloud>();
    }
}
