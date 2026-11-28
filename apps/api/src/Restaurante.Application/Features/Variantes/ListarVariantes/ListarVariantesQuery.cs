using MediatR;

namespace Restaurante.Application.Features.Variantes.ListarVariantes;

public sealed record ListarVariantesQuery(Guid PlatilloId) : IRequest<IReadOnlyList<VarianteDto>>;
