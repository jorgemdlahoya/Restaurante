using MediatR;

namespace Restaurante.Application.Features.OpcionesModificador.ListarOpciones;

public sealed record ListarOpcionesQuery(Guid GrupoId) : IRequest<IReadOnlyList<OpcionDto>>;
