using MediatR;

namespace Restaurante.Application.Features.Variantes.CrearVariante;

public sealed record CrearVarianteCommand(Guid PlatilloId, DatosVarianteDto Datos) : IRequest<VarianteDto>;
