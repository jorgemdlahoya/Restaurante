using MediatR;
using Restaurante.Application.Abstracciones;

namespace Restaurante.Application.Features.OpcionesModificador.CambiarEstadoOpcion;

/// <summary>Activa o desactiva una opción (011/RF-07).</summary>
public sealed class CambiarEstadoOpcionHandler(IGrupoModificadoresRepository grupos, IOpcionModificadorRepository opciones)
    : IRequestHandler<CambiarEstadoOpcionCommand, OpcionDto>
{
    public async Task<OpcionDto> Handle(CambiarEstadoOpcionCommand request, CancellationToken cancellationToken)
    {
        var opcion = await OpcionDelContexto.ObtenerAsync(grupos, opciones, request.Id, cancellationToken);

        // El validador (pipeline) garantiza que Activa tiene valor.
        if (request.Activa is true)
        {
            opcion.Activar();
        }
        else
        {
            opcion.Desactivar();
        }

        await opciones.GuardarCambiosAsync(cancellationToken);
        return OpcionDto.Desde(opcion);
    }
}
