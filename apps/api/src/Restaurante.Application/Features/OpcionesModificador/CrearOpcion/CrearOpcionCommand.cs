using MediatR;

namespace Restaurante.Application.Features.OpcionesModificador.CrearOpcion;

public sealed record CrearOpcionCommand(Guid GrupoId, DatosOpcionDto Datos) : IRequest<OpcionDto>;
