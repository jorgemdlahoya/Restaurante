using Restaurante.Domain.Comun;

namespace Restaurante.Domain.Menu;

/// <summary>Marca de que un platillo está agotado en una sucursal (010/RF-02). Su ausencia significa disponible.</summary>
public sealed class PlatilloAgotado : IEntidadDeSucursal
{
    // Requerido por EF Core.
    private PlatilloAgotado()
    {
    }

    private PlatilloAgotado(Guid restauranteId, Guid sucursalId, Guid platilloId, Guid marcadoPor, DateTimeOffset marcadoEn)
    {
        RestauranteId = restauranteId;
        SucursalId = sucursalId;
        PlatilloId = platilloId;
        MarcadoPor = marcadoPor;
        MarcadoEn = marcadoEn;
    }

    public Guid RestauranteId { get; private set; }
    public Guid SucursalId { get; private set; }
    public Guid PlatilloId { get; private set; }
    public DateTimeOffset MarcadoEn { get; private set; }
    public Guid MarcadoPor { get; private set; }

    public static PlatilloAgotado Crear(
        Guid restauranteId, Guid sucursalId, Guid platilloId, Guid marcadoPor, DateTimeOffset marcadoEn) =>
        new(restauranteId, sucursalId, platilloId, marcadoPor, marcadoEn);
}
