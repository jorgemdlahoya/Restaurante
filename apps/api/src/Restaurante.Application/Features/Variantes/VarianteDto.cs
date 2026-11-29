using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.Variantes;

public sealed record VarianteDto(Guid Id, Guid PlatilloId, string Nombre, decimal Precio, string? Sku, bool Activa)
{
    public static VarianteDto Desde(Variante variante) =>
        new(variante.Id, variante.PlatilloId, variante.Nombre, variante.Precio, variante.Sku, variante.Activa);
}
