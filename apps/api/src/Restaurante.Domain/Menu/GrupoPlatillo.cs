using Restaurante.Domain.Comun;

namespace Restaurante.Domain.Menu;

/// <summary>Vínculo de un grupo de modificadores con todo un platillo (009/RF-10).</summary>
public sealed class GrupoPlatillo : IEntidadDeRestaurante
{
    // Requerido por EF Core.
    private GrupoPlatillo()
    {
    }

    private GrupoPlatillo(Guid restauranteId, Guid grupoId, Guid platilloId, DateTimeOffset vinculadoEn)
    {
        RestauranteId = restauranteId;
        GrupoId = grupoId;
        PlatilloId = platilloId;
        VinculadoEn = vinculadoEn;
    }

    public Guid RestauranteId { get; private set; }
    public Guid GrupoId { get; private set; }
    public Guid PlatilloId { get; private set; }
    public DateTimeOffset VinculadoEn { get; private set; }

    public static GrupoPlatillo Crear(Guid restauranteId, Guid grupoId, Guid platilloId, DateTimeOffset vinculadoEn) =>
        new(restauranteId, grupoId, platilloId, vinculadoEn);
}
