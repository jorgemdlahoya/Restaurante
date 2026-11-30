using Restaurante.Domain.Menu;

namespace Restaurante.Domain.Tests.Menu;

public class VinculosGrupoTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact(DisplayName = "009/RF-10: un vínculo guarda grupo, destino, restaurante y fecha (platillo)")]
    public void GrupoPlatillo_GuardaDatos()
    {
        var (rid, gid, pid) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        var v = GrupoPlatillo.Crear(rid, gid, pid, Ahora);

        Assert.Equal(rid, v.RestauranteId);
        Assert.Equal(gid, v.GrupoId);
        Assert.Equal(pid, v.PlatilloId);
        Assert.Equal(Ahora, v.VinculadoEn);
    }

    [Fact(DisplayName = "009/RF-10: un vínculo guarda grupo, destino, restaurante y fecha (variante)")]
    public void GrupoVariante_GuardaDatos()
    {
        var (rid, gid, vid) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        var v = GrupoVariante.Crear(rid, gid, vid, Ahora);

        Assert.Equal(rid, v.RestauranteId);
        Assert.Equal(gid, v.GrupoId);
        Assert.Equal(vid, v.VarianteId);
        Assert.Equal(Ahora, v.VinculadoEn);
    }
}
