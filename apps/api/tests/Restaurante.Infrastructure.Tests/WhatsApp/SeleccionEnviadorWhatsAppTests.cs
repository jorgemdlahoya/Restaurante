using Microsoft.Extensions.DependencyInjection;
using Restaurante.Application.Abstracciones;
using Restaurante.Infrastructure.Persistencia;
using Restaurante.Infrastructure.WhatsApp;

namespace Restaurante.Infrastructure.Tests.WhatsApp;

/// <summary>Selección de las piezas reales o simuladas según el token (031/RF-10). Resolver no llama a Meta ni a la base.</summary>
public sealed class SeleccionEnviadorWhatsAppTests
{
    private const string Cadena = "Host=no-existe;Database=prueba;Username=u;Password=p";
    private const string ClaveJwt = "clave-de-prueba-con-al-menos-32-caracteres";

    private static ServiceProvider Proveedor(string? token)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<IContextoRestaurante>(_ => new ContextoRestauranteFijo(null));
        services.AddScoped<IContextoSucursal>(_ => new ContextoSucursalFijo(null));
        services.AddInfrastructureServices(Cadena, ClaveJwt, null, token);
        return services.BuildServiceProvider(validateScopes: true);
    }

    [Fact(DisplayName = "031/RF-10: con token se resuelven EnviadorWhatsAppCloud y MensajeroWhatsAppCloud")]
    public void Con_token_se_usan_las_piezas_reales()
    {
        using var proveedor = Proveedor("token");
        using var ambito = proveedor.CreateScope();

        Assert.IsType<EnviadorWhatsAppCloud>(ambito.ServiceProvider.GetRequiredService<IEnviadorWhatsApp>());
        Assert.IsType<MensajeroWhatsAppCloud>(ambito.ServiceProvider.GetRequiredService<IMensajeroWhatsApp>());
    }

    [Theory(DisplayName = "031/RF-10: sin token o con token vacío se resuelven EnviadorWhatsAppRegistro y MensajeroWhatsAppBuzon")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Sin_token_se_usan_las_simuladas(string? token)
    {
        using var proveedor = Proveedor(token);
        using var ambito = proveedor.CreateScope();

        Assert.IsType<EnviadorWhatsAppRegistro>(ambito.ServiceProvider.GetRequiredService<IEnviadorWhatsApp>());
        Assert.IsType<MensajeroWhatsAppBuzon>(ambito.ServiceProvider.GetRequiredService<IMensajeroWhatsApp>());
        Assert.Null(ambito.ServiceProvider.GetService<ClienteCloudApiWhatsApp>());
    }
}
