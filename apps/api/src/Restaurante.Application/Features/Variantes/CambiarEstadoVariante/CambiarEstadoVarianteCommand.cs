using MediatR;

namespace Restaurante.Application.Features.Variantes.CambiarEstadoVariante;

public sealed record CambiarEstadoVarianteCommand(Guid Id, bool? Activa) : IRequest<VarianteDto>;
