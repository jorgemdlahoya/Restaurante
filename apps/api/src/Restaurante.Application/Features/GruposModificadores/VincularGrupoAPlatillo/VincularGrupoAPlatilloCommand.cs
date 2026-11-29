using MediatR;

namespace Restaurante.Application.Features.GruposModificadores.VincularGrupoAPlatillo;

public sealed record VincularGrupoAPlatilloCommand(Guid PlatilloId, Guid? GrupoId) : IRequest;
