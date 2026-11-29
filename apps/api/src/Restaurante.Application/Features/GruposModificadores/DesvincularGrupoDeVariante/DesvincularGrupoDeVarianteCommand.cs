using MediatR;

namespace Restaurante.Application.Features.GruposModificadores.DesvincularGrupoDeVariante;

public sealed record DesvincularGrupoDeVarianteCommand(Guid VarianteId, Guid GrupoId) : IRequest;
