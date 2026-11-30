using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.GruposModificadores;

/// <summary>
/// Comprueba que el nombre del grupo sea único entre los grupos vigentes del restaurante, sin distinguir
/// mayúsculas ni espacios (009/RF-03).
/// </summary>
public sealed class ComprobadorUnicidadGrupo(IGrupoModificadoresRepository grupos)
{
    public async Task ComprobarAsync(string nombre, Guid? excluirId, CancellationToken ct)
    {
        if (await grupos.ExisteNombreAsync(GrupoModificadores.NormalizarNombre(nombre), excluirId, ct))
        {
            throw new ConflictoCamposException(new Dictionary<string, string[]>
            {
                ["nombre"] = [MensajesGrupo.NombreRepetido],
            });
        }
    }
}
