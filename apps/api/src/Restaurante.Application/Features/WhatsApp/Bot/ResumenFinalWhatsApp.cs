using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Features.WhatsApp.Bot;

/// <summary>
/// Resumen final del cierre (025/RF-05, RF-06; 026/RF-16 a RF-18): <c>Vista</c> sólo con las líneas a la venta
/// ((precio actual + extras) × cantidad, con los nombres de sus opciones), <c>NoDisponibles</c> los ids de las líneas
/// que el menú ya no ofrece (variante u opción retirada) y <c>Precios</c> el precio unitario actual, con extras, por id
/// de línea a la venta.
/// </summary>
public sealed record CierreCalculado(
    VistaCarrito Vista, IReadOnlyList<Guid> NoDisponibles, IReadOnlyDictionary<Guid, decimal> Precios);

/// <summary>
/// Calcula precios y disponibilidad del carrito con el mismo menú ofrecido y validador que el pedido web, para que el
/// pedido por WhatsApp registre exactamente lo que el resumen final mostró. Las opciones de cada línea van al
/// validador como conjunto, igual que en el resumen del carrito.
/// </summary>
public sealed class ResumenFinalWhatsApp(ConstructorMenuOfrecido constructor, ResumenCarritoWhatsApp resumen)
{
    public async Task<CierreCalculado> CalcularAsync(CarritoWhatsApp carrito, CancellationToken ct)
    {
        var lineas = carrito.Lineas.OrderBy(l => l.Orden).ToList();
        var menu = await constructor.ConstruirAsync(ct);
        // Sólo importan los cambios «quitada»; los de precio se ignoran porque aquí se usa el precio actual.
        var solicitadas = lineas
            .Select(l => new LineaSolicitada(l.VarianteId, l.OpcionIds, l.Cantidad, l.PrecioMostrado ?? 0m))
            .ToList();
        var validacion = ValidadorPedido.Validar(menu, solicitadas);
        var quitadas = validacion.Cambios.Where(c => c.Tipo == "quitada").Select(c => c.Indice).ToHashSet();

        var vista = new List<LineaVista>();
        var noDisponibles = new List<Guid>();
        var precios = new Dictionary<Guid, decimal>();
        var articulos = 0;
        var total = 0m;
        // El validador devuelve, en orden, sólo las líneas que no quitó.
        var validadas = 0;
        for (var i = 0; i < lineas.Count; i++)
        {
            var linea = lineas[i];
            if (quitadas.Contains(i))
            {
                noDisponibles.Add(linea.Id);
                continue;
            }

            var valida = validacion.Lineas[validadas++];
            var nombre = await resumen.NombreLineaAsync(linea.VarianteId, ct);
            if (nombre is null)
            {
                continue;
            }

            var subtotal = valida.PrecioUnitario * linea.Cantidad;
            vista.Add(new LineaVista(linea.Id, nombre, linea.Cantidad, subtotal, valida.Opciones.Select(o => o.Nombre).ToList()));
            precios[linea.Id] = valida.PrecioUnitario;
            articulos += linea.Cantidad;
            total += subtotal;
        }

        return new CierreCalculado(new VistaCarrito(vista, articulos, total), noDisponibles, precios);
    }
}
