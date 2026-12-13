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
    IReadOnlyList<VarianteWhatsApp> Variantes,
    bool ExigeGrupoObligatorio = false)
{
    /// <summary>Las variantes que se pueden pedir por WhatsApp (sin grupo obligatorio visible propio).</summary>
    public IReadOnlyList<VarianteWhatsApp> VariantesPedibles => ExigeGrupoObligatorio ? [] : Variantes.Where(v => v.Pedible).ToList();

    /// <summary>Sin grupo obligatorio visible del platillo y con alguna variante pedible.</summary>
    public bool SePuedePedir => !ExigeGrupoObligatorio && Variantes.Any(v => v.Pedible);
}

/// <summary>Variante a la venta; <c>Pedible</c> = sin grupo obligatorio visible propio.</summary>
public sealed record VarianteWhatsApp(Guid Id, string Nombre, decimal Precio, bool Pedible);

/// <summary>
/// Menú a la venta de la sucursal del contexto, con las mismas reglas de disponibilidad y orden que
/// <c>ObtenerMenuPublicoHandler</c>. Los modificadores no se muestran; sólo se usa si exigen un grupo obligatorio
/// visible (mismo criterio que el menú web: grupo activo y completo con <c>Minimo &gt; 0</c>).
/// </summary>
public sealed class MenuWhatsApp(IDisponibilidadRepository disponibilidad, IGrupoModificadoresRepository grupos)
{
    public async Task<VistaMenuWhatsApp> CargarAsync(CancellationToken ct)
    {
        var menu = await disponibilidad.CargarMenuALaVentaAsync(ct);
        var platillosAgotados = await disponibilidad.ListarPlatillosAgotadosAsync(ct);
        var variantesAgotadas = await disponibilidad.ListarVariantesAgotadasAsync(ct);

        var obligatorios = GruposVisibles.Filtrar(await grupos.ListarVinculosDeGruposActivosAsync(ct))
            .Where(v => v.Grupo.EsObligatorio).ToList();
        var platillosObligatorios = obligatorios.Where(v => v.PlatilloId is not null).Select(v => v.PlatilloId!.Value).ToHashSet();
        var variantesObligatorias = obligatorios.Where(v => v.VarianteId is not null).Select(v => v.VarianteId!.Value).ToHashSet();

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
                    ofrecidas.Select(v => new VarianteWhatsApp(v.Id, v.Nombre, v.Precio, !variantesObligatorias.Contains(v.Id))).ToList(),
                    platillosObligatorios.Contains(platillo.Id)));
            }

            if (platillos.Count > 0)
            {
                categorias.Add(new CategoriaWhatsApp(categoria.Id, categoria.Nombre, categoria.NombreCorto, platillos));
            }
        }

        return new VistaMenuWhatsApp(categorias);
    }
}
