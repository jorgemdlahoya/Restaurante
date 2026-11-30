namespace Restaurante.Domain.Menu;

/// <summary>Regla de qué variantes de un platillo se ofrecen en una sucursal, descontando lo agotado (010/RF-06).</summary>
public static class VariantesOfrecidas
{
    /// <summary>
    /// Las variantes a la venta (007/RF-14) menos las agotadas en la sucursal; si el platillo está agotado, ninguna.
    /// Conserva el orden de <see cref="VariantesALaVenta.De"/>.
    /// </summary>
    public static IReadOnlyList<Variante> De(
        Categoria categoria,
        Platillo platillo,
        IEnumerable<Variante> variantes,
        bool platilloAgotado,
        IReadOnlySet<Guid> variantesAgotadas)
    {
        ArgumentNullException.ThrowIfNull(variantesAgotadas);

        if (platilloAgotado)
        {
            return [];
        }

        return VariantesALaVenta.De(categoria, platillo, variantes)
            .Where(v => !variantesAgotadas.Contains(v.Id))
            .ToList();
    }
}
