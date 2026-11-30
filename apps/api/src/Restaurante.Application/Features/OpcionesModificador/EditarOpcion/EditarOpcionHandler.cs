using MediatR;
using Restaurante.Application.Abstracciones;

namespace Restaurante.Application.Features.OpcionesModificador.EditarOpcion;

/// <summary>
/// Edita nombre, costo extra y orden de la opción (011/RF-06). El orden es validación (400), existencia (404) y
/// unicidad del nombre en el grupo, sin contar la propia opción (409).
/// </summary>
public sealed class EditarOpcionHandler(
    IGrupoModificadoresRepository grupos,
    IOpcionModificadorRepository opciones,
    ComprobadorUnicidadOpcion unicidad) : IRequestHandler<EditarOpcionCommand, OpcionDto>
{
    public async Task<OpcionDto> Handle(EditarOpcionCommand request, CancellationToken cancellationToken)
    {
        var opcion = await OpcionDelContexto.ObtenerAsync(grupos, opciones, request.Id, cancellationToken);

        var datos = request.Datos.ADominio();
        await unicidad.ComprobarAsync(opcion.GrupoId, datos.Nombre, opcion.Id, cancellationToken);

        opcion.Editar(datos);
        await opciones.GuardarCambiosAsync(cancellationToken);

        return OpcionDto.Desde(opcion);
    }
}
