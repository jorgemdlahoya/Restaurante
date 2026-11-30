using MediatR;

namespace Restaurante.Application.Features.OpcionesModificador.CambiarEstadoOpcion;

public sealed record CambiarEstadoOpcionCommand(Guid Id, bool? Activa) : IRequest<OpcionDto>;
