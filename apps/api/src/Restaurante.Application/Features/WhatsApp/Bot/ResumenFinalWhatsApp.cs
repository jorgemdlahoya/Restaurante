using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Features.WhatsApp.Bot;

/// <summary>
/// Resumen final del cierre (025/RF-05, RF-06): <c>Vista</c> sólo con las líneas a la venta (precio actual × cantidad),
/// <c>NoDisponibles</c> las variantes que el menú ya no ofrece y <c>Precios</c> el precio unitario actual por variante a
/// la venta.
/// </summary>
public sealed record CierreCalculado(
    VistaCarrito Vista, IReadOnlyList<Guid> NoDisponibles, IReadOnlyDictionary<Guid, decimal> Precios);

/// <summary>
/// Calcula precios y disponibilidad del carrito con el mismo menú ofrecido y validador que el pedido web, para que el
/// pedido por WhatsApp registre exactamente lo que el resumen final mostró.
/// </summary>
public sealed class ResumenFinalWhatsApp(ConstructorMenuOfrecido constructor, ResumenCarritoWhatsApp resumen)
{
    public async Task<CierreCalculado> CalcularAsync(CarritoWhatsApp carrito, CancellationToken ct)
    {
        var lineas = carrito.Lineas.OrderBy(l => l.Orden).ToList();
        var menu = await constructor.ConstruirAsync(ct);
        // Sólo importan los cambios «quitada»; los de precio se ignoran porque aquí se usa el precio actual.
        var solicitadas = lineas
            .Select(l => new LineaSolicitada(l.VarianteId, [], l.Cantidad, l.PrecioMostrado ?? 0m))
            .ToList();
        var validacion = ValidadorPedido.Validar(menu, solicitadas);
        var quitadas = validacion.Cambios.Where(c => c.Tipo == "quitada").Select(c => c.Indice).ToHashSet();

        var vista = new List<LineaVista>();
        var noDisponibles = new List<Guid>();
        var precios = new Dictionary<Guid, decimal>();
        var articulos = 0;
        var total = 0m;
        for (var i = 0; i < lineas.Count; i++)
        {
            var linea = lineas[i];
            if (quitadas.Contains(i))
            {
                noDisponibles.Add(linea.VarianteId);
                continue;
            }

            var nombre = await resumen.NombreLineaAsync(linea.VarianteId, ct);
            if (nombre is null)
            {
                continue;
            }

            var precio = menu.Variantes[linea.VarianteId].Precio;
            var subtotal = precio * linea.Cantidad;
            vista.Add(new LineaVista(nombre, linea.Cantidad, subtotal, []));
            precios[linea.VarianteId] = precio;
            articulos += linea.Cantidad;
            total += subtotal;
        }

        return new CierreCalculado(new VistaCarrito(vista, articulos, total), noDisponibles, precios);
    }
}
