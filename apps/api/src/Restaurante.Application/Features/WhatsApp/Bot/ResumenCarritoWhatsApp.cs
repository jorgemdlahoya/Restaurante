using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Features.WhatsApp.Bot;

/// <summary>Resumen del carrito con precios y disponibilidad actuales. <c>Subtotal</c> nulo = ya no disponible.</summary>
public sealed record VistaCarrito(IReadOnlyList<LineaVista> Lineas, int Articulos, decimal Total);

public sealed record LineaVista(Guid LineaId, string Descripcion, int Cantidad, decimal? Subtotal, IReadOnlyList<string> Opciones);

/// <summary>
/// Calcula el resumen de un carrito (024/RF-10, RF-13, RF-14): el precio y la venta salen del menú vigente; el
/// nombre del platillo, del catálogo (aunque ya no esté a la venta). Una variante que ya no existe en el catálogo
/// se omite del resumen.
/// </summary>
public sealed class ResumenCarritoWhatsApp(
    IPlatilloRepository platillos, IVarianteRepository variantes, ConstructorMenuOfrecido constructor)
{
    public async Task<VistaCarrito> CalcularAsync(CarritoWhatsApp carrito, VistaMenuWhatsApp menu, CancellationToken ct)
    {
        var precios = menu.Categorias
            .SelectMany(c => c.Platillos)
            .SelectMany(p => p.Variantes)
            .ToDictionary(v => v.Id, v => v.Precio);
        var ofrecido = await constructor.ConstruirAsync(ct);

        var lineas = new List<LineaVista>();
        var articulos = 0;
        var total = 0m;
        foreach (var linea in carrito.Lineas.OrderBy(l => l.Orden))
        {
            var nombre = await NombreLineaAsync(linea.VarianteId, ct);
            if (nombre is null)
            {
                continue;
            }

            if (precios.TryGetValue(linea.VarianteId, out var precio) && Valuar(ofrecido, linea) is { } valuada)
            {
                var subtotal = (precio + valuada.Extras) * linea.Cantidad;
                lineas.Add(new LineaVista(linea.Id, nombre, linea.Cantidad, subtotal, valuada.Nombres));
                articulos += linea.Cantidad;
                total += subtotal;
            }
            else
            {
                lineas.Add(new LineaVista(linea.Id, nombre, linea.Cantidad, null, []));
            }
        }

        return new VistaCarrito(lineas, articulos, total);
    }

    /// <summary>
    /// Extras y nombres de las opciones de la línea (026/RF-16, RF-17, RF-18), o <c>null</c> si ya no vale: una opción
    /// que ya no se ofrece o un grupo que ya no cumple su mínimo (mismo <see cref="ValidadorPedido"/> que el pedido).
    /// Una línea sin opciones cuya variante el menú ofrecido no conoce se valora sólo con el menú del chat.
    /// </summary>
    private static (decimal Extras, IReadOnlyList<string> Nombres)? Valuar(MenuOfrecido ofrecido, LineaCarritoWhatsApp linea)
    {
        if (!ofrecido.Variantes.TryGetValue(linea.VarianteId, out var variante))
        {
            return linea.OpcionIds.Count == 0 ? (0m, []) : null;
        }

        var opciones = variante.Grupos.SelectMany(g => g.Opciones).DistinctBy(o => o.Id).ToDictionary(o => o.Id);
        if (linea.OpcionIds.Any(id => !opciones.ContainsKey(id)))
        {
            return null;
        }

        var extras = linea.OpcionIds.Sum(id => opciones[id].PrecioExtra);
        var resultado = ValidadorPedido.Validar(
            ofrecido, [new LineaSolicitada(variante.Id, linea.OpcionIds, linea.Cantidad, variante.Precio + extras)]);
        if (resultado.Lineas.Count != 1 || resultado.Cambios.Count != 0)
        {
            return null;
        }

        return (extras, linea.OpcionIds.Select(id => opciones[id].Nombre).ToList());
    }

    /// <summary>
    /// Nombre completo del platillo, con « (variante)» si el platillo tiene más de una variante activa en el
    /// catálogo; <c>null</c> si la variante o su platillo ya no existen.
    /// </summary>
    public async Task<string?> NombreLineaAsync(Guid varianteId, CancellationToken ct)
    {
        var variante = await variantes.ObtenerPorIdAsync(varianteId, ct);
        if (variante is null)
        {
            return null;
        }

        var platillo = await platillos.ObtenerPorIdAsync(variante.PlatilloId, ct);
        if (platillo is null)
        {
            return null;
        }

        var activas = (await variantes.ListarPorPlatilloAsync(platillo.Id, ct)).Count(v => v.Activa);
        return activas > 1 ? $"{platillo.Nombre} ({variante.Nombre})" : platillo.Nombre;
    }
}
