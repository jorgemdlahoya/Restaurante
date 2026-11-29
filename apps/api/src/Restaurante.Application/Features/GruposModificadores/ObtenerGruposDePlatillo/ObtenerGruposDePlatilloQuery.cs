using MediatR;

namespace Restaurante.Application.Features.GruposModificadores.ObtenerGruposDePlatillo;

public sealed record ObtenerGruposDePlatilloQuery(Guid PlatilloId) : IRequest<GruposDePlatilloDto>;
