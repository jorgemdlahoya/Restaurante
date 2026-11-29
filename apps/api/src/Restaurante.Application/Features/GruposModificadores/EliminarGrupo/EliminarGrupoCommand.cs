using MediatR;

namespace Restaurante.Application.Features.GruposModificadores.EliminarGrupo;

public sealed record EliminarGrupoCommand(Guid Id) : IRequest;
