using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.OpcionesModificador;

/// <summary>Resolución común de la opción a modificar (011/RF-09).</summary>
internal static class OpcionDelContexto
{
    /// <summary>
    /// La opción no eliminada del restaurante del contexto cuyo grupo tampoco está eliminado; si no,
    /// <see cref="NoEncontradoException"/> con <see cref="MensajesOpcion.NoEncontrada"/>.
    /// </summary>
    public static async Task<OpcionModificador> ObtenerAsync(
        IGrupoModificadoresRepository grupos, IOpcionModificadorRepository opciones, Guid id, CancellationToken ct)
    {
        var opcion = await opciones.ObtenerPorIdAsync(id, ct);
        if (opcion is null || await grupos.ObtenerPorIdAsync(opcion.GrupoId, ct) is null)
        {
            throw new NoEncontradoException(MensajesOpcion.NoEncontrada);
        }

        return opcion;
    }
}
