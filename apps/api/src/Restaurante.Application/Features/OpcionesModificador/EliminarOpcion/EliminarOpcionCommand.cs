using MediatR;

namespace Restaurante.Application.Features.OpcionesModificador.EliminarOpcion;

public sealed record EliminarOpcionCommand(Guid Id) : IRequest;
