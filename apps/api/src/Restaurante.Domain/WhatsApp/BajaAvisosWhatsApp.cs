using Restaurante.Domain.Comun;

namespace Restaurante.Domain.WhatsApp;

/// <summary>Baja de avisos de un cliente en una sucursal: una fila por (sucursal, teléfono) (023/RF-20).</summary>
public sealed class BajaAvisosWhatsApp : IEntidadDeSucursal
{
    // Requerido por EF Core.
    private BajaAvisosWhatsApp()
    {
        Telefono = string.Empty;
    }

    private BajaAvisosWhatsApp(Guid restauranteId, Guid sucursalId, string telefono, DateTimeOffset ahora)
    {
        Id = Guid.NewGuid();
        RestauranteId = restauranteId;
        SucursalId = sucursalId;
        Telefono = telefono;
        DadaDeBajaEn = ahora;
    }

    public Guid Id { get; private set; }
    public Guid RestauranteId { get; private set; }
    public Guid SucursalId { get; private set; }
    public string Telefono { get; private set; }
    public DateTimeOffset DadaDeBajaEn { get; private set; }

    public static BajaAvisosWhatsApp Crear(Guid restauranteId, Guid sucursalId, string telefono, DateTimeOffset ahora)
    {
        TelefonoWhatsApp.ExigirE164(telefono);
        return new BajaAvisosWhatsApp(restauranteId, sucursalId, telefono, ahora);
    }
}
