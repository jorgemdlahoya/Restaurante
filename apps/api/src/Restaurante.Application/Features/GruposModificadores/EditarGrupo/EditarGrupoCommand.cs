using MediatR;

namespace Restaurante.Application.Features.GruposModificadores.EditarGrupo;

public sealed record EditarGrupoCommand(Guid Id, DatosGrupoDto Datos) : IRequest<GrupoModificadoresDto>;
