using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.GruposModificadores;
using Restaurante.Domain.Menu;

namespace Restaurante.WebApi.Tests.Infraestructura;

/// <summary>Almacén de grupos de modificadores y sus vínculos, compartido por todas las peticiones de una <see cref="FabricaApi"/>, sin filtrar.</summary>
public sealed class AlmacenGrupos
{
    public List<GrupoModificadores> Grupos { get; } = new();

    public List<GrupoPlatillo> VinculosPlatillo { get; } = new();

    public List<GrupoVariante> VinculosVariante { get; } = new();
}

/// <summary>
/// Repositorio por petición que emula el filtro global de EF: sólo ve los grupos y vínculos del
/// <see cref="IContextoRestaurante"/> de la petición y no eliminados. El uso se calcula como la base: platillos
/// distintos y no eliminados, vinculados directamente o por una variante no eliminada.
/// </summary>
public sealed class GrupoModificadoresRepositoryEnMemoria(
    AlmacenGrupos almacen,
    AlmacenPlatillos platillos,
    AlmacenVariantes variantes,
    AlmacenOpciones opciones,
    IContextoRestaurante contexto) : IGrupoModificadoresRepository
{
    private IEnumerable<GrupoModificadores> Visibles =>
        almacen.Grupos.Where(g => g.RestauranteId == contexto.RestauranteId && g.EliminadaEn is null);

    private IEnumerable<GrupoPlatillo> VinculosPlatilloVisibles =>
        almacen.VinculosPlatillo.Where(v =>
            v.RestauranteId == contexto.RestauranteId && Visibles.Any(g => g.Id == v.GrupoId));

    private IEnumerable<GrupoVariante> VinculosVarianteVisibles =>
        almacen.VinculosVariante.Where(v =>
            v.RestauranteId == contexto.RestauranteId && Visibles.Any(g => g.Id == v.GrupoId));

    private int Uso(Guid grupoId)
    {
        var vigentes = platillos.Platillos
            .Where(p => p.RestauranteId == contexto.RestauranteId && p.EliminadaEn is null)
            .Select(p => p.Id).ToHashSet();
        var vigentesVariantes = variantes.Variantes
            .Where(v => v.RestauranteId == contexto.RestauranteId && v.EliminadaEn is null);
        var directos = VinculosPlatilloVisibles.Where(v => v.GrupoId == grupoId).Select(v => v.PlatilloId);
        var porVariante = VinculosVarianteVisibles.Where(v => v.GrupoId == grupoId)
            .Join(vigentesVariantes, v => v.VarianteId, variante => variante.Id, (_, variante) => variante.PlatilloId);
        return directos.Concat(porVariante).Where(vigentes.Contains).Distinct().Count();
    }

    private int OpcionesActivas(Guid grupoId) =>
        opciones.Opciones.Count(o =>
            o.GrupoId == grupoId && o.Activa && o.RestauranteId == contexto.RestauranteId && o.EliminadaEn is null);

    private GrupoConUso ConUso(GrupoModificadores grupo) => new(grupo, Uso(grupo.Id), OpcionesActivas(grupo.Id));

    public Task<GrupoModificadores?> ObtenerPorIdAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(Visibles.FirstOrDefault(g => g.Id == id));

    public Task<IReadOnlyList<GrupoConUso>> ListarConUsoAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<GrupoConUso>>(Visibles
            .OrderBy(g => g.Nombre, StringComparer.Ordinal).ThenBy(g => g.Id).Select(ConUso).ToList());

    public Task<int> ContarPlatillosQueLoUsanAsync(Guid grupoId, CancellationToken ct) =>
        Task.FromResult(Uso(grupoId));

    public Task<int> ContarOpcionesActivasAsync(Guid grupoId, CancellationToken ct) =>
        Task.FromResult(OpcionesActivas(grupoId));

    public Task<bool> ExisteNombreAsync(string nombreNormalizado, Guid? excluirId, CancellationToken ct) =>
        Task.FromResult(Visibles.Any(g => g.Id != excluirId && g.NombreNormalizado == nombreNormalizado));

    public Task<bool> TieneVinculosAsync(Guid grupoId, CancellationToken ct) =>
        Task.FromResult(
            VinculosPlatilloVisibles.Any(v => v.GrupoId == grupoId)
            || VinculosVarianteVisibles.Any(v => v.GrupoId == grupoId));

    public Task<IReadOnlyList<GrupoConUso>> ListarDePlatilloAsync(Guid platilloId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<GrupoConUso>>(VinculosPlatilloVisibles
            .Where(v => v.PlatilloId == platilloId)
            .OrderBy(v => v.VinculadoEn).ThenBy(v => v.GrupoId)
            .Select(v => ConUso(Visibles.First(g => g.Id == v.GrupoId))).ToList());

    public Task<IReadOnlyList<GrupoDeVariante>> ListarDeVariantesAsync(
        IReadOnlyCollection<Guid> varianteIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<GrupoDeVariante>>(VinculosVarianteVisibles
            .Where(v => varianteIds.Contains(v.VarianteId))
            .OrderBy(v => v.VinculadoEn).ThenBy(v => v.GrupoId)
            .Select(v => new GrupoDeVariante(v.VarianteId, ConUso(Visibles.First(g => g.Id == v.GrupoId)))).ToList());

    public Task<IReadOnlyList<VinculoDeGrupoActivo>> ListarVinculosDeGruposActivosAsync(CancellationToken ct)
    {
        var activos = Visibles.Where(g => g.Activo).ToDictionary(g => g.Id);
        var dePlatillo = VinculosPlatilloVisibles.Where(v => activos.ContainsKey(v.GrupoId))
            .Select(v => new VinculoDeGrupoActivo(v.PlatilloId, null, activos[v.GrupoId], OpcionesActivas(v.GrupoId)));
        var deVariante = VinculosVarianteVisibles.Where(v => activos.ContainsKey(v.GrupoId))
            .Select(v => new VinculoDeGrupoActivo(null, v.VarianteId, activos[v.GrupoId], OpcionesActivas(v.GrupoId)));
        return Task.FromResult<IReadOnlyList<VinculoDeGrupoActivo>>(dePlatillo.Concat(deVariante).ToList());
    }

    public Task<GrupoPlatillo?> ObtenerVinculoPlatilloAsync(Guid grupoId, Guid platilloId, CancellationToken ct) =>
        Task.FromResult(VinculosPlatilloVisibles.FirstOrDefault(v => v.GrupoId == grupoId && v.PlatilloId == platilloId));

    public Task<GrupoVariante?> ObtenerVinculoVarianteAsync(Guid grupoId, Guid varianteId, CancellationToken ct) =>
        Task.FromResult(VinculosVarianteVisibles.FirstOrDefault(v => v.GrupoId == grupoId && v.VarianteId == varianteId));

    public Task<IReadOnlyList<GrupoPlatillo>> ListarVinculosDePlatilloParaModificarAsync(
        Guid platilloId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<GrupoPlatillo>>(
            VinculosPlatilloVisibles.Where(v => v.PlatilloId == platilloId).ToList());

    public Task<IReadOnlyList<GrupoVariante>> ListarVinculosDeVariantesParaModificarAsync(
        IReadOnlyCollection<Guid> varianteIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<GrupoVariante>>(
            VinculosVarianteVisibles.Where(v => varianteIds.Contains(v.VarianteId)).ToList());

    public void Agregar(GrupoModificadores grupo) => almacen.Grupos.Add(grupo);

    public void AgregarVinculo(GrupoPlatillo vinculo) => almacen.VinculosPlatillo.Add(vinculo);

    public void AgregarVinculo(GrupoVariante vinculo) => almacen.VinculosVariante.Add(vinculo);

    public void QuitarVinculo(GrupoPlatillo vinculo) => almacen.VinculosPlatillo.Remove(vinculo);

    public void QuitarVinculo(GrupoVariante vinculo) => almacen.VinculosVariante.Remove(vinculo);

    public Task GuardarCambiosAsync(CancellationToken ct)
    {
        // Como la clave primaria de la base: un vínculo repetido no se guarda y se traduce a conflicto.
        if (almacen.VinculosPlatillo.GroupBy(v => (v.GrupoId, v.PlatilloId)).Any(g => g.Count() > 1)
            || almacen.VinculosVariante.GroupBy(v => (v.GrupoId, v.VarianteId)).Any(g => g.Count() > 1))
        {
            throw new ConflictoException(MensajesGrupo.YaVinculado);
        }

        return Task.CompletedTask;
    }
}
