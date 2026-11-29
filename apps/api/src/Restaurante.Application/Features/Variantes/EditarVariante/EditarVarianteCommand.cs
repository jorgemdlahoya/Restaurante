using MediatR;

namespace Restaurante.Application.Features.Variantes.EditarVariante;

public sealed record EditarVarianteCommand(Guid Id, DatosVarianteDto Datos) : IRequest<VarianteDto>;
