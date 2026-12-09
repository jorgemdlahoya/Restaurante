namespace Restaurante.Domain.Pedidos;

/// <summary>Valida las líneas de un pedido contra el menú ofrecido y calcula los precios (015/RF-04, RF-10).
/// Mismas reglas de grupo que la web: cada opción pertenece a un grupo que aplica a la variante,
/// cada grupo cumple mínimo ≤ elegidas ≤ máximo y no hay opciones repetidas.</summary>
public static class ValidadorPedido
{
    public static ResultadoValidacion Validar(MenuOfrecido menu, IReadOnlyList<LineaSolicitada> lineas)
    {
        var validadas = new List<LineaValidada>();
        var cambios = new List<CambioPedido>();

        for (var i = 0; i < lineas.Count; i++)
        {
            var solicitada = lineas[i];
            var opciones = ResolverOpciones(menu, solicitada, out var variante);
            if (opciones is null || variante is null)
            {
                cambios.Add(new CambioPedido(i, "quitada", null, null));
                continue;
            }

            var precio = variante.Precio + opciones.Sum(o => o.PrecioExtra);
            if (precio != solicitada.PrecioUnitarioVisto)
            {
                cambios.Add(new CambioPedido(i, "precio", solicitada.PrecioUnitarioVisto, precio));
            }

            validadas.Add(new LineaValidada(variante, opciones, solicitada.Cantidad, precio));
        }

        return new ResultadoValidacion(validadas, cambios, validadas.Sum(l => l.PrecioUnitario * l.Cantidad));
    }

    private static List<OpcionOfrecida>? ResolverOpciones(MenuOfrecido menu, LineaSolicitada linea, out VarianteOfrecida? variante)
    {
        if (!menu.Variantes.TryGetValue(linea.VarianteId, out variante))
        {
            return null;
        }

        if (linea.OpcionIds.Distinct().Count() != linea.OpcionIds.Count)
        {
            return null;
        }

        // Un grupo puede venir vinculado al platillo y a la variante: cuenta una vez (la primera aparición).
        var grupos = variante.Grupos.GroupBy(g => g.Id).Select(g => g.First()).ToList();
        var porGrupo = grupos.ToDictionary(g => g.Id, _ => 0);
        var elegidas = new List<OpcionOfrecida>();
        foreach (var opcionId in linea.OpcionIds)
        {
            var grupo = grupos.FirstOrDefault(g => g.Opciones.Any(o => o.Id == opcionId));
            if (grupo is null)
            {
                return null;
            }

            porGrupo[grupo.Id]++;
            elegidas.Add(grupo.Opciones.First(o => o.Id == opcionId));
        }

        var cumple = grupos.All(g => porGrupo[g.Id] >= g.Minimo && porGrupo[g.Id] <= g.Maximo);
        return cumple ? elegidas : null;
    }
}
