using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;

namespace Restaurante.Application.Features.GruposModificadores.EliminarGrupo;

/// <summary>
/// Elimina un grupo (borrado lógico): sale del catálogo y libera su nombre (009/RF-07). Un grupo con algún vínculo,
/// aunque esté inactivo, no se elimina (009/RF-08).
/// </summary>
public sealed class EliminarGrupoHandler(IGrupoModificadoresRepository grupos, IReloj reloj)
    : IRequestHandler<EliminarGrupoCommand>
{
    public async Task Handle(EliminarGrupoCommand request, CancellationToken cancellationToken)
    {
        var grupo = await GrupoDelContexto.ObtenerAsync(grupos, request.Id, cancellationToken);

        if (await grupos.TieneVinculosAsync(grupo.Id, cancellationToken))
        {
            throw new ConflictoException(MensajesGrupo.EnUso);
        }

        grupo.Eliminar(reloj.Ahora);
        await grupos.GuardarCambiosAsync(cancellationToken);
    }
}
