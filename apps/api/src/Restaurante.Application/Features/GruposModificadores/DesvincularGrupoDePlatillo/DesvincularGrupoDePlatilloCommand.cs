using MediatR;

namespace Restaurante.Application.Features.GruposModificadores.DesvincularGrupoDePlatillo;

public sealed record DesvincularGrupoDePlatilloCommand(Guid PlatilloId, Guid GrupoId) : IRequest;
