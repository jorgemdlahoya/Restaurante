using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.MenuPublico.ObtenerMenuPublico;

/// <summary>
/// Arma el menú público con lecturas fijas: la sucursal (debe estar activa), menú a la venta, platillos agotados,
/// variantes agotadas, vínculos de grupos y opciones activas de los grupos visibles (012/RNF-04, 013/RNF-04).
/// </summary>
/// <exception cref="SucursalNoDisponibleException">La sucursal del contexto no existe o está inactiva.</exception>
public sealed class ObtenerMenuPublicoHandler(
    IDisponibilidadRepository disponibilidad,
    IGrupoModificadoresRepository grupos,
    IOpcionModificadorRepository opciones,
    ISucursalRepository sucursales,
    IContextoSucursal contextoSucursal)
    : IRequestHandler<ObtenerMenuPublicoQuery, MenuPublicoDto>
{
    private sealed record GrupoConDto(GrupoModificadores Grupo, MenuPublicoGrupoDto Dto);

    private sealed record GruposDelMenu(
        IReadOnlyDictionary<Guid, IReadOnlyList<GrupoConDto>> PorPlatillo,
        IReadOnlyDictionary<Guid, IReadOnlyList<GrupoConDto>> PorVariante);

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
        var vinculos = GruposVisibles.Filtrar(await grupos.ListarVinculosDeGruposActivosAsync(cancellationToken)).ToList();
        var (platillosConGrupo, variantesConGrupo) = GruposVisibles.De(vinculos);
        var gruposDelMenu = await ConstruirGruposAsync(vinculos, cancellationToken);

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
                var dto = Convertir(platillo, TipoPlatilloPublico.De(ofrecidas, hayGrupos), ofrecidas, gruposDelMenu);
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

    private async Task<GruposDelMenu> ConstruirGruposAsync(
        IReadOnlyList<VinculoDeGrupoActivo> vinculos, CancellationToken ct)
    {
        var ids = vinculos.Select(v => v.Grupo.Id).Distinct().ToList();
        var activas = await opciones.ListarActivasDeGruposAsync(ids, ct);
        // El orden de la base depende de la colación de Postgres: se reordena en memoria para ser determinista.
        var opcionesPorGrupo = activas.GroupBy(o => o.GrupoId).ToDictionary(
            g => g.Key,
            g => (IReadOnlyList<MenuPublicoOpcionDto>)g
                .OrderBy(o => o.Orden).ThenBy(o => o.NombreNormalizado, StringComparer.Ordinal).ThenBy(o => o.Id)
                .Select(o => new MenuPublicoOpcionDto(o.Id, o.Nombre, o.PrecioExtra)).ToList());

        GrupoConDto Armar(GrupoModificadores g) => new(g, new MenuPublicoGrupoDto(
            g.Id, g.Nombre, g.Minimo, g.Maximo, g.EsObligatorio, opcionesPorGrupo.GetValueOrDefault(g.Id) ?? []));

        return new GruposDelMenu(
            Agrupar(vinculos, v => v.PlatilloId, Armar),
            Agrupar(vinculos, v => v.VarianteId, Armar));
    }

    private static Dictionary<Guid, IReadOnlyList<GrupoConDto>> Agrupar(
        IEnumerable<VinculoDeGrupoActivo> vinculos, Func<VinculoDeGrupoActivo, Guid?> clave, Func<GrupoModificadores, GrupoConDto> armar) =>
        vinculos.Where(v => clave(v) is not null)
            .GroupBy(v => clave(v)!.Value)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<GrupoConDto>)g.Select(v => armar(v.Grupo)).ToList());

    /// <summary>Sin repetidos (por id), sin los <paramref name="excluir"/>, por nombre normalizado (ordinal) e id.</summary>
    private static List<MenuPublicoGrupoDto> Ordenar(IEnumerable<GrupoConDto>? grupos, ISet<Guid> excluir) =>
        (grupos ?? [])
            .Where(g => !excluir.Contains(g.Grupo.Id))
            .GroupBy(g => g.Grupo.Id).Select(g => g.First())
            .OrderBy(g => g.Grupo.NombreNormalizado, StringComparer.Ordinal).ThenBy(g => g.Grupo.Id)
            .Select(g => g.Dto).ToList();

    private static MenuPublicoPlatilloDto? Convertir(
        Platillo platillo, TipoPlatilloPublico? tipo, IReadOnlyList<Variante> ofrecidas, GruposDelMenu grupos)
    {
        switch (tipo)
        {
            case TipoPlatilloPublico.Simple s:
                return new MenuPublicoPlatilloDto(
                    platillo.Id, platillo.Nombre, platillo.Descripcion, "simple", s.VarianteId, s.Precio, null);
            case TipoPlatilloPublico.Configurable c:
                var delPlatillo = Ordenar(grupos.PorPlatillo.GetValueOrDefault(platillo.Id), new HashSet<Guid>());
                // Un grupo ya vinculado al platillo no se repite en las variantes.
                var idsDelPlatillo = delPlatillo.Select(g => g.Id).ToHashSet();
                var variantes = ofrecidas.Select(v => new MenuPublicoVarianteDto(
                    v.Id, v.Nombre, v.Precio, Ordenar(grupos.PorVariante.GetValueOrDefault(v.Id), idsDelPlatillo))).ToList();
                return new MenuPublicoPlatilloDto(
                    platillo.Id, platillo.Nombre, platillo.Descripcion, "configurable", null, null, c.PrecioDesde,
                    platillo.Ingredientes, delPlatillo, variantes);
            default:
                return null;
        }
    }
}
