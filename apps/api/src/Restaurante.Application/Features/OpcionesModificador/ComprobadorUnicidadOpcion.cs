using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.OpcionesModificador;

/// <summary>
/// Comprueba que el nombre de la opción sea único entre las opciones vigentes de su grupo, sin distinguir
/// mayúsculas ni espacios (011/RF-03).
/// </summary>
public sealed class ComprobadorUnicidadOpcion(IOpcionModificadorRepository opciones)
{
    public async Task ComprobarAsync(Guid grupoId, string nombre, Guid? excluirId, CancellationToken ct)
    {
        if (await opciones.ExisteNombreAsync(grupoId, OpcionModificador.NormalizarNombre(nombre), excluirId, ct))
        {
            throw new ConflictoCamposException(new Dictionary<string, string[]>
            {
                ["nombre"] = [MensajesOpcion.NombreRepetido],
            });
        }
    }
}
