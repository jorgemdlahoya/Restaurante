using MediatR;

namespace Restaurante.Application.Features.GruposModificadores.ObtenerGruposDeVariante;

/// <summary>Grupos efectivos de una variante: primero los del platillo y después los propios.</summary>
public sealed record ObtenerGruposDeVarianteQuery(Guid VarianteId) : IRequest<IReadOnlyList<GrupoModificadoresDto>>;
