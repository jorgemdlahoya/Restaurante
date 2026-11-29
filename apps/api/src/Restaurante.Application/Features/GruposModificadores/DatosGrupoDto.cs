using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.GruposModificadores;

/// <summary>
/// Datos editables de un grupo tal como llegan por la API. Todo es anulable para que los faltantes los valide
/// <see cref="ValidadorDatosGrupo"/>; el dominio sólo recibe datos ya validados.
/// </summary>
public sealed record DatosGrupoDto(string? Nombre, int? Minimo, int? Maximo)
{
    public DatosGrupoModificadores ADominio() => new(Nombre ?? string.Empty, Minimo ?? 0, Maximo ?? 0);
}
