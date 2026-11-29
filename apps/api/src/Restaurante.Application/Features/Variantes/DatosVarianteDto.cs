using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.Variantes;

/// <summary>
/// Datos editables de una variante tal como llegan por la API (el platillo va aparte). Todo es anulable para que
/// los faltantes los valide <see cref="ValidadorDatosVariante"/>; el dominio sólo recibe datos ya validados.
/// </summary>
public sealed record DatosVarianteDto(string? Nombre, decimal? Precio, string? Sku)
{
    public DatosVariante ADominio() => new(Nombre ?? string.Empty, Precio ?? 0m, Sku);
}
