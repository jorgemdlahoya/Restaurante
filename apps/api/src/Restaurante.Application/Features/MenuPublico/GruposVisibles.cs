using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.MenuPublico;

/// <summary>Qué platillos y variantes tienen al menos un grupo visible: activo y completo (011/RF-13).</summary>
public static class GruposVisibles
{
    /// <summary>Los vínculos cuyo grupo está activo y completo.</summary>
    public static IEnumerable<VinculoDeGrupoActivo> Filtrar(IEnumerable<VinculoDeGrupoActivo> vinculos)
    {
        ArgumentNullException.ThrowIfNull(vinculos);
        return vinculos.Where(v => v.Grupo.Activo && GrupoCompleto.Es(v.Grupo, v.OpcionesActivas));
    }

    public static (IReadOnlySet<Guid> Platillos, IReadOnlySet<Guid> Variantes) De(
        IEnumerable<VinculoDeGrupoActivo> vinculos)
    {
        var platillos = new HashSet<Guid>();
        var variantes = new HashSet<Guid>();
        foreach (var vinculo in Filtrar(vinculos))
        {
            if (vinculo.PlatilloId is { } platilloId)
            {
                platillos.Add(platilloId);
            }

            if (vinculo.VarianteId is { } varianteId)
            {
                variantes.Add(varianteId);
            }
        }

        return (platillos, variantes);
    }
}
