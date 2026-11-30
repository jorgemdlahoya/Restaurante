using Restaurante.Domain.Comun;

namespace Restaurante.Domain.Menu;

/// <summary>Vínculo de un grupo de modificadores con una variante concreta (009/RF-10).</summary>
public sealed class GrupoVariante : IEntidadDeRestaurante
{
    // Requerido por EF Core.
    private GrupoVariante()
    {
    }

    private GrupoVariante(Guid restauranteId, Guid grupoId, Guid varianteId, DateTimeOffset vinculadoEn)
    {
        RestauranteId = restauranteId;
        GrupoId = grupoId;
        VarianteId = varianteId;
        VinculadoEn = vinculadoEn;
    }

    public Guid RestauranteId { get; private set; }
    public Guid GrupoId { get; private set; }
    public Guid VarianteId { get; private set; }
    public DateTimeOffset VinculadoEn { get; private set; }

    public static GrupoVariante Crear(Guid restauranteId, Guid grupoId, Guid varianteId, DateTimeOffset vinculadoEn) =>
        new(restauranteId, grupoId, varianteId, vinculadoEn);
}
