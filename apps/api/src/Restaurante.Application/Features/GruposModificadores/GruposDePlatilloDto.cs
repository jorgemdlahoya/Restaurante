namespace Restaurante.Application.Features.GruposModificadores;

/// <summary>Los grupos propios de una variante (sin los del platillo). Sin grupos, la lista va vacía.</summary>
public sealed record GruposDeVarianteDto(Guid VarianteId, string Nombre, IReadOnlyList<GrupoModificadoresDto> Grupos);

/// <summary>Los grupos que aplican a todo el platillo y los de cada una de sus variantes (009/RF-16).</summary>
public sealed record GruposDePlatilloDto(
    IReadOnlyList<GrupoModificadoresDto> Platillo, IReadOnlyList<GruposDeVarianteDto> Variantes);
