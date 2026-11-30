using MediatR;

namespace Restaurante.Application.Features.GruposModificadores.VincularGrupoAVariante;

public sealed record VincularGrupoAVarianteCommand(Guid VarianteId, Guid? GrupoId) : IRequest;
