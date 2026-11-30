using MediatR;

namespace Restaurante.Application.Features.GruposModificadores.CambiarEstadoGrupo;

public sealed record CambiarEstadoGrupoCommand(Guid Id, bool? Activo) : IRequest<GrupoModificadoresDto>;
