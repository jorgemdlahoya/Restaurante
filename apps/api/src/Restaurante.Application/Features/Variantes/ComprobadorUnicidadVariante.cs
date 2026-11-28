using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.Variantes;

/// <summary>
/// Comprueba la unicidad del nombre (por platillo) y del SKU (por restaurante) entre las variantes vigentes,
/// sin distinguir mayúsculas ni espacios, y avisa de todos los campos repetidos a la vez.
/// </summary>
public sealed class ComprobadorUnicidadVariante(IVarianteRepository variantes)
{
    public async Task ComprobarAsync(
        Guid platilloId, string nombre, string? sku, Guid? excluirId, CancellationToken ct)
    {
        var errores = new Dictionary<string, string[]>();

        if (await variantes.ExisteNombreAsync(platilloId, Variante.NormalizarNombre(nombre), excluirId, ct))
        {
            errores["nombre"] = [MensajesVariante.NombreRepetido];
        }

        if (!string.IsNullOrWhiteSpace(sku)
            && await variantes.ExisteSkuAsync(Variante.NormalizarSku(sku), excluirId, ct))
        {
            errores["sku"] = [MensajesVariante.SkuRepetido];
        }

        if (errores.Count > 0)
        {
            throw new ConflictoCamposException(errores);
        }
    }
}
