using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.MenuPublico.ObtenerMenuPublico;

/// <summary>
/// Arma el menú público con cinco lecturas fijas: la sucursal (debe estar activa), menú a la venta, platillos
/// agotados, variantes agotadas y vínculos de grupos (012/RNF-04).
/// </summary>
/// <exception cref="SucursalNoDisponibleException">La sucursal del contexto no existe o está inactiva.</exception>
public sealed class ObtenerMenuPublicoHandler(
    IDisponibilidadRepository disponibilidad,
    IGrupoModificadoresRepository grupos,
    ISucursalRepository sucursales,
    IContextoSucursal contextoSucursal)
    : IRequestHandler<ObtenerMenuPublicoQuery, MenuPublicoDto>
{
    public async Task<MenuPublicoDto> Handle(ObtenerMenuPublicoQuery request, CancellationToken cancellationToken)
    {
        var sucursal = contextoSucursal.SucursalId is { } id ? await sucursales.ObtenerPorIdAsync(id, cancellationToken) : null;
        if (sucursal is null || !sucursal.Activa)
        {
            throw new SucursalNoDisponibleException();
        }

        var menu = await disponibilidad.CargarMenuALaVentaAsync(cancellationToken);
        var platillosAgotados = await disponibilidad.ListarPlatillosAgotadosAsync(cancellationToken);
        var variantesAgotadas = await disponibilidad.ListarVariantesAgotadasAsync(cancellationToken);
        var (platillosConGrupo, variantesConGrupo) =
            GruposVisibles.De(await grupos.ListarVinculosDeGruposActivosAsync(cancellationToken));

        var variantesPorPlatillo = menu.Variantes.ToLookup(v => v.PlatilloId);
        var platillosPorCategoria = menu.Platillos.ToLookup(p => p.CategoriaId);

        var categorias = new List<MenuPublicoCategoriaDto>();
        foreach (var categoria in menu.Categorias
                     .OrderBy(c => c.Orden).ThenBy(c => c.NombreNormalizado, StringComparer.Ordinal).ThenBy(c => c.Id))
        {
            var platillos = new List<MenuPublicoPlatilloDto>();
            foreach (var platillo in platillosPorCategoria[categoria.Id]
                         .OrderBy(p => p.Orden).ThenBy(p => p.NombreNormalizado, StringComparer.Ordinal).ThenBy(p => p.Id))
            {
                var ofrecidas = VariantesOfrecidas.De(
                    categoria, platillo, variantesPorPlatillo[platillo.Id],
                    platillosAgotados.Contains(platillo.Id), variantesAgotadas);
                // Un grupo de una variante agotada no cuenta: sólo las ofrecidas (Foco 2).
                var hayGrupos = platillosConGrupo.Contains(platillo.Id) || ofrecidas.Any(v => variantesConGrupo.Contains(v.Id));
                var dto = Convertir(platillo, TipoPlatilloPublico.De(ofrecidas, hayGrupos));
                if (dto is not null)
                {
                    platillos.Add(dto);
                }
            }

            if (platillos.Count > 0)
            {
                categorias.Add(new MenuPublicoCategoriaDto(categoria.Id, categoria.Nombre, platillos));
            }
        }

        return new MenuPublicoDto(categorias);
    }

    private static MenuPublicoPlatilloDto? Convertir(Platillo platillo, TipoPlatilloPublico? tipo) => tipo switch
    {
        TipoPlatilloPublico.Simple s => new MenuPublicoPlatilloDto(
            platillo.Id, platillo.Nombre, platillo.Descripcion, "simple", s.VarianteId, s.Precio, null),
        TipoPlatilloPublico.Configurable c => new MenuPublicoPlatilloDto(
            platillo.Id, platillo.Nombre, platillo.Descripcion, "configurable", null, null, c.PrecioDesde),
        _ => null,
    };
}
