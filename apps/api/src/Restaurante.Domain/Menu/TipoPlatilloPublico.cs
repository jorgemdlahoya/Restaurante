namespace Restaurante.Domain.Menu;

/// <summary>
/// Cómo se presenta un platillo en el menú público: simple (una variante sin grupos visibles, se pide tal cual)
/// o configurable (se muestra "desde" el menor precio; 012/RF-02, RF-03).
/// </summary>
public abstract record TipoPlatilloPublico
{
    private TipoPlatilloPublico()
    {
    }

    /// <summary>Platillo que se pide directo: una sola variante ofrecida y ningún grupo visible.</summary>
    public sealed record Simple(Guid VarianteId, decimal Precio) : TipoPlatilloPublico;

    /// <summary>Platillo con varias variantes ofrecidas o con grupos visibles; <paramref name="PrecioDesde"/> es el menor precio.</summary>
    public sealed record Configurable(decimal PrecioDesde) : TipoPlatilloPublico;

    /// <summary>Decide el tipo a partir de las variantes ofrecidas (010/RF-06); <c>null</c> si no hay ninguna.</summary>
    public static TipoPlatilloPublico? De(IReadOnlyList<Variante> variantesOfrecidas, bool hayGruposVisibles)
    {
        ArgumentNullException.ThrowIfNull(variantesOfrecidas);

        if (variantesOfrecidas.Count == 0)
        {
            return null;
        }

        if (variantesOfrecidas.Count == 1 && !hayGruposVisibles)
        {
            var unica = variantesOfrecidas[0];
            return new Simple(unica.Id, unica.Precio);
        }

        return new Configurable(variantesOfrecidas.Min(v => v.Precio));
    }
}
