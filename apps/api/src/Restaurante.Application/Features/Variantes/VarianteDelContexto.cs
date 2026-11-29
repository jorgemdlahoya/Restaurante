using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.Variantes;

/// <summary>Resolución común de la variante a modificar (007/RF-11).</summary>
internal static class VarianteDelContexto
{
    /// <summary>
    /// La variante del restaurante del contexto, no eliminada y cuyo platillo también está visible;
    /// si no, <see cref="NoEncontradoException"/>.
    /// </summary>
    public static async Task<Variante> ObtenerAsync(
        IPlatilloRepository platillos, IVarianteRepository variantes, Guid id, CancellationToken ct)
    {
        var variante = await variantes.ObtenerPorIdAsync(id, ct)
            ?? throw new NoEncontradoException(MensajesVariante.NoEncontrada);
        _ = await platillos.ObtenerPorIdAsync(variante.PlatilloId, ct)
            ?? throw new NoEncontradoException(MensajesVariante.NoEncontrada);
        return variante;
    }
}
