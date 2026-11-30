using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.Disponibilidad;

/// <summary>Variante con su marca de agotada en la sucursal.</summary>
public sealed record DisponibilidadVarianteDto(Guid Id, string Nombre, bool Agotada);

/// <summary>Platillo con su marca de agotado y sus variantes activas, por precio y nombre.</summary>
public sealed record DisponibilidadPlatilloDto(
    Guid Id, string Nombre, bool Agotado, IReadOnlyList<DisponibilidadVarianteDto> Variantes)
{
    /// <summary>Arma el platillo con sus variantes activas ordenadas por precio y nombre.</summary>
    public static DisponibilidadPlatilloDto Desde(
        Platillo platillo, IEnumerable<Variante> activas, bool agotado, IReadOnlySet<Guid> variantesAgotadas)
    {
        ArgumentNullException.ThrowIfNull(platillo);
        ArgumentNullException.ThrowIfNull(activas);
        ArgumentNullException.ThrowIfNull(variantesAgotadas);
        var variantes = activas
            .OrderBy(v => v.Precio)
            .ThenBy(v => v.NombreNormalizado, StringComparer.Ordinal)
            .ThenBy(v => v.Id)
            .Select(v => new DisponibilidadVarianteDto(v.Id, v.Nombre, variantesAgotadas.Contains(v.Id)))
            .ToList();
        return new DisponibilidadPlatilloDto(platillo.Id, platillo.Nombre, agotado, variantes);
    }
}

/// <summary>Categoría activa con sus platillos a la venta.</summary>
public sealed record DisponibilidadCategoriaDto(Guid Id, string Nombre, IReadOnlyList<DisponibilidadPlatilloDto> Platillos);

/// <summary>Disponibilidad de la sucursal del contexto (010/RF-01).</summary>
public sealed record DisponibilidadDto(IReadOnlyList<DisponibilidadCategoriaDto> Categorias);
