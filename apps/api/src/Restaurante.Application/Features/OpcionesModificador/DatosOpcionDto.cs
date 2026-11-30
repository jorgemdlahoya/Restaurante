using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.OpcionesModificador;

/// <summary>
/// Datos editables de una opción tal como llegan por la API. Todo es anulable para que los faltantes los valide
/// <see cref="ValidadorDatosOpcion"/>; el dominio sólo recibe datos ya validados.
/// </summary>
public sealed record DatosOpcionDto(string? Nombre, decimal? PrecioExtra, int? Orden)
{
    public DatosOpcionModificador ADominio() => new(Nombre ?? string.Empty, PrecioExtra ?? 0m, Orden ?? 0);
}
