using MediatR;

namespace Restaurante.Application.Features.GruposModificadores.ListarGrupos;

public sealed record ListarGruposQuery : IRequest<IReadOnlyList<GrupoModificadoresDto>>;
