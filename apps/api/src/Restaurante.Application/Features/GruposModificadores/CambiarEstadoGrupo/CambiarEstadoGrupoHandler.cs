using MediatR;
using Restaurante.Application.Abstracciones;

namespace Restaurante.Application.Features.GruposModificadores.CambiarEstadoGrupo;

/// <summary>Activa o desactiva un grupo sin tocar sus vínculos (009/RF-06).</summary>
public sealed class CambiarEstadoGrupoHandler(IGrupoModificadoresRepository grupos)
    : IRequestHandler<CambiarEstadoGrupoCommand, GrupoModificadoresDto>
{
    public async Task<GrupoModificadoresDto> Handle(
        CambiarEstadoGrupoCommand request, CancellationToken cancellationToken)
    {
        var grupo = await GrupoDelContexto.ObtenerAsync(grupos, request.Id, cancellationToken);

        // El validador (pipeline) garantiza que Activo tiene valor.
        if (request.Activo is true)
        {
            grupo.Activar();
        }
        else
        {
            grupo.Desactivar();
        }

        await grupos.GuardarCambiosAsync(cancellationToken);

        var uso = await grupos.ContarPlatillosQueLoUsanAsync(grupo.Id, cancellationToken);
        var opciones = await grupos.ContarOpcionesActivasAsync(grupo.Id, cancellationToken);
        return GrupoModificadoresDto.Desde(new GrupoConUso(grupo, uso, opciones));
    }
}
