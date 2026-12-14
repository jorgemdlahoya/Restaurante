using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.MenuPublico;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.WhatsApp.Bot;

public sealed record VistaMenuWhatsApp(IReadOnlyList<CategoriaWhatsApp> Categorias);

public sealed record CategoriaWhatsApp(Guid Id, string Nombre, string? NombreCorto, IReadOnlyList<PlatilloWhatsApp> Platillos);

/// <summary>Un platillo a la venta; una sola variante significa precio único.</summary>
public sealed record PlatilloWhatsApp(
    Guid Id,
    Guid CategoriaId,
    string Nombre,
    string? NombreCorto,
    string? Descripcion,
    IReadOnlyList<string> Ingredientes,
    IReadOnlyList<VarianteWhatsApp> Variantes);

/// <summary>Variante a la venta, con su precio.</summary>
public sealed record VarianteWhatsApp(Guid Id, string Nombre, decimal Precio);

/// <summary>
/// Menú a la venta de la sucursal del contexto, con las mismas reglas de disponibilidad y orden que
/// <c>ObtenerMenuPublicoHandler</c>. Todo platillo a la venta se puede pedir (026/RF-01, RF-02): los grupos de
/// modificadores se recorren después, al elegir la variante.
/// </summary>
public sealed class MenuWhatsApp(IDisponibilidadRepository disponibilidad)
{
    public async Task<VistaMenuWhatsApp> CargarAsync(CancellationToken ct)
    {
        var menu = await disponibilidad.CargarMenuALaVentaAsync(ct);
        var platillosAgotados = await disponibilidad.ListarPlatillosAgotadosAsync(ct);
        var variantesAgotadas = await disponibilidad.ListarVariantesAgotadasAsync(ct);

        var variantesPorPlatillo = menu.Variantes.ToLookup(v => v.PlatilloId);
        var platillosPorCategoria = menu.Platillos.ToLookup(p => p.CategoriaId);

        var categorias = new List<CategoriaWhatsApp>();
        foreach (var categoria in menu.Categorias
                     .OrderBy(c => c.Orden).ThenBy(c => c.NombreNormalizado, StringComparer.Ordinal).ThenBy(c => c.Id))
        {
            var platillos = new List<PlatilloWhatsApp>();
            foreach (var platillo in platillosPorCategoria[categoria.Id]
                         .OrderBy(p => p.Orden).ThenBy(p => p.NombreNormalizado, StringComparer.Ordinal).ThenBy(p => p.Id))
            {
                var ofrecidas = VariantesOfrecidas.De(
                    categoria, platillo, variantesPorPlatillo[platillo.Id],
                    platillosAgotados.Contains(platillo.Id), variantesAgotadas);
                if (ofrecidas.Count == 0)
                {
                    continue;
                }

                platillos.Add(new PlatilloWhatsApp(
                    platillo.Id, categoria.Id, platillo.Nombre, platillo.NombreCorto, platillo.Descripcion,
                    platillo.Ingredientes,
                    ofrecidas.Select(v => new VarianteWhatsApp(v.Id, v.Nombre, v.Precio)).ToList()));
            }

            if (platillos.Count > 0)
            {
                categorias.Add(new CategoriaWhatsApp(categoria.Id, categoria.Nombre, categoria.NombreCorto, platillos));
            }
        }

        return new VistaMenuWhatsApp(categorias);
    }
}
