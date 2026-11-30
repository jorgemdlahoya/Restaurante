using Restaurante.Domain.Comun;

namespace Restaurante.Domain.Menu;

/// <summary>Marca de que una variante está agotada en una sucursal (010/RF-03). Su ausencia significa disponible.</summary>
public sealed class VarianteAgotada : IEntidadDeSucursal
{
    // Requerido por EF Core.
    private VarianteAgotada()
    {
    }

    private VarianteAgotada(Guid restauranteId, Guid sucursalId, Guid varianteId, Guid marcadoPor, DateTimeOffset marcadoEn)
    {
        RestauranteId = restauranteId;
        SucursalId = sucursalId;
        VarianteId = varianteId;
        MarcadoPor = marcadoPor;
        MarcadoEn = marcadoEn;
    }

    public Guid RestauranteId { get; private set; }
    public Guid SucursalId { get; private set; }
    public Guid VarianteId { get; private set; }
    public DateTimeOffset MarcadoEn { get; private set; }
    public Guid MarcadoPor { get; private set; }

    public static VarianteAgotada Crear(
        Guid restauranteId, Guid sucursalId, Guid varianteId, Guid marcadoPor, DateTimeOffset marcadoEn) =>
        new(restauranteId, sucursalId, varianteId, marcadoPor, marcadoEn);
}
