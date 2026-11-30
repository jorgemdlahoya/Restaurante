using MediatR;
using Restaurante.Application.Abstracciones;

namespace Restaurante.Application.Features.OpcionesModificador.EliminarOpcion;

/// <summary>Elimina una opción (borrado lógico): sale de la lista y libera su nombre en el grupo (011/RF-08).</summary>
public sealed class EliminarOpcionHandler(
    IGrupoModificadoresRepository grupos, IOpcionModificadorRepository opciones, IReloj reloj)
    : IRequestHandler<EliminarOpcionCommand>
{
    public async Task Handle(EliminarOpcionCommand request, CancellationToken cancellationToken)
    {
        var opcion = await OpcionDelContexto.ObtenerAsync(grupos, opciones, request.Id, cancellationToken);

        opcion.Eliminar(reloj.Ahora);
        await opciones.GuardarCambiosAsync(cancellationToken);
    }
}
