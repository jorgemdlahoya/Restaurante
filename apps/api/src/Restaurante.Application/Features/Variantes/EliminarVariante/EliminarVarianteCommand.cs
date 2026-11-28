using MediatR;

namespace Restaurante.Application.Features.Variantes.EliminarVariante;

public sealed record EliminarVarianteCommand(Guid Id) : IRequest;
