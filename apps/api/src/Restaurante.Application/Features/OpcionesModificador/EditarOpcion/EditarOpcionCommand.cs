using MediatR;

namespace Restaurante.Application.Features.OpcionesModificador.EditarOpcion;

public sealed record EditarOpcionCommand(Guid Id, DatosOpcionDto Datos) : IRequest<OpcionDto>;
