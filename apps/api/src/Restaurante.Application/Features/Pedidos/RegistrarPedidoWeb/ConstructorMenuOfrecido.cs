using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.MenuPublico;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;

/// <summary>
/// Arma el <see cref="MenuOfrecido"/> de la sucursal del contexto con las mismas lecturas fijas que el menú público
/// (menú a la venta, agotados, vínculos de grupos visibles y opciones activas), sin consultas por línea
/// (012/RNF-04, 013/RNF-04, 015/RNF-01): lo que el menú público no ofrece, no se puede pedir.
/// </summary>
public sealed class ConstructorMenuOfrecido(
    IDisponibilidadRepository disponibilidad,
    IGrupoModificadoresRepository grupos,
    IOpcionModificadorRepository opciones)
{
    public async Task<MenuOfrecido> ConstruirAsync(CancellationToken ct)
    {
        var menu = await disponibilidad.CargarMenuALaVentaAsync(ct);
        var platillosAgotados = await disponibilidad.ListarPlatillosAgotadosAsync(ct);
        var variantesAgotadas = await disponibilidad.ListarVariantesAgotadasAsync(ct);
        var vinculos = GruposVisibles.Filtrar(await grupos.ListarVinculosDeGruposActivosAsync(ct)).ToList();
        var gruposOfrecidos = await ConstruirGruposAsync(vinculos, ct);

        var delPlatillo = AgruparPor(vinculos, v => v.PlatilloId, gruposOfrecidos);
        var delaVariante = AgruparPor(vinculos, v => v.VarianteId, gruposOfrecidos);
        var variantesPorPlatillo = menu.Variantes.ToLookup(v => v.PlatilloId);
        var platillosPorCategoria = menu.Platillos.ToLookup(p => p.CategoriaId);

        var ofrecidas = new Dictionary<Guid, VarianteOfrecida>();
        foreach (var categoria in menu.Categorias)
        {
            foreach (var platillo in platillosPorCategoria[categoria.Id])
            {
                var variantes = VariantesOfrecidas.De(
                    categoria, platillo, variantesPorPlatillo[platillo.Id],
                    platillosAgotados.Contains(platillo.Id), variantesAgotadas);
                foreach (var variante in variantes)
                {
                    // Orden de 013/RF-02 (026/RF-03): los del platillo por nombre normalizado, luego los de la variante;
                    // un grupo vinculado a ambos cuenta una vez, en la posición del platillo.
                    var grupos = delPlatillo.GetValueOrDefault(platillo.Id, [])
                        .Concat(delaVariante.GetValueOrDefault(variante.Id, []))
                        .GroupBy(g => g.Id).Select(g => g.First())
                        .ToList();
                    ofrecidas[variante.Id] = new VarianteOfrecida(
                        variante.Id, platillo.Id, platillo.Nombre, variante.Nombre, variantes.Count > 1, variante.Precio, grupos);
                }
            }
        }

        return new MenuOfrecido(ofrecidas);
    }

    private async Task<Dictionary<Guid, GrupoOfrecido>> ConstruirGruposAsync(
        IReadOnlyList<VinculoDeGrupoActivo> vinculos, CancellationToken ct)
    {
        var porId = vinculos.Select(v => v.Grupo).DistinctBy(g => g.Id).ToDictionary(g => g.Id);
        var activas = await opciones.ListarActivasDeGruposAsync(porId.Keys.ToList(), ct);
        var opcionesPorGrupo = activas.ToLookup(o => o.GrupoId);

        return porId.ToDictionary(
            p => p.Key,
            p => new GrupoOfrecido(
                p.Key, p.Value.Nombre, p.Value.Minimo, p.Value.Maximo,
                opcionesPorGrupo[p.Key]
                    .OrderBy(o => o.Orden).ThenBy(o => o.NombreNormalizado, StringComparer.Ordinal).ThenBy(o => o.Id)
                    .Select(o => new OpcionOfrecida(o.Id, p.Value.Nombre, o.Nombre, o.PrecioExtra))
                    .ToList()));
    }

    private static Dictionary<Guid, IReadOnlyList<GrupoOfrecido>> AgruparPor(
        IEnumerable<VinculoDeGrupoActivo> vinculos, Func<VinculoDeGrupoActivo, Guid?> clave,
        IReadOnlyDictionary<Guid, GrupoOfrecido> gruposOfrecidos) =>
        vinculos.Where(v => clave(v) is not null)
            .GroupBy(v => clave(v)!.Value)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<GrupoOfrecido>)g
                    .OrderBy(v => v.Grupo.NombreNormalizado, StringComparer.Ordinal).ThenBy(v => v.Grupo.Id)
                    .Select(v => gruposOfrecidos[v.Grupo.Id]).ToList());
}
