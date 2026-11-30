using MediatR;

namespace Restaurante.Application.Features.GruposModificadores.CrearGrupo;

public sealed record CrearGrupoCommand(DatosGrupoDto Datos) : IRequest<GrupoModificadoresDto>;
