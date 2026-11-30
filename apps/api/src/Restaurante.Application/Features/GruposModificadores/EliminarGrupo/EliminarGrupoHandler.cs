using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;

namespace Restaurante.Application.Features.GruposModificadores.EliminarGrupo;

/// <summary>
/// Elimina un grupo (borrado lógico): sale del catálogo y libera su nombre (009/RF-07). Un grupo con algún vínculo,
/// aunque esté inactivo, no se elimina (009/RF-08). Al eliminarlo se eliminan también sus opciones (011/RF-10), en el
/// mismo guardado: el repositorio de opciones comparte el DbContext con el de grupos.
/// </summary>
public sealed class EliminarGrupoHandler(
    IGrupoModificadoresRepository grupos, IOpcionModificadorRepository opciones, IReloj reloj)
    : IRequestHandler<EliminarGrupoCommand>
{
    public async Task Handle(EliminarGrupoCommand request, CancellationToken cancellationToken)
    {
        var grupo = await GrupoDelContexto.ObtenerAsync(grupos, request.Id, cancellationToken);

        if (await grupos.TieneVinculosAsync(grupo.Id, cancellationToken))
        {
            throw new ConflictoException(MensajesGrupo.EnUso);
        }

        var ahora = reloj.Ahora;
        grupo.Eliminar(ahora);
        foreach (var opcion in await opciones.ListarParaModificarAsync(grupo.Id, cancellationToken))
        {
            opcion.Eliminar(ahora);
        }

        await grupos.GuardarCambiosAsync(cancellationToken);
    }
}
