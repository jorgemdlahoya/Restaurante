using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.GruposModificadores;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Tests.Dobles;

/// <summary>
/// Repositorio en memoria que emula el filtro global de EF: sólo ve los grupos (y vínculos) del restaurante del
/// contexto y no eliminados. El uso se calcula como la base: platillos distintos y no eliminados, vinculados
/// directamente o por una variante no eliminada. Para eso lee los dobles de platillos y variantes (sin ellos, pedir el
/// uso lanza <see cref="InvalidOperationException"/>). <see cref="Grupos"/> y los vínculos exponen el almacén completo.
/// </summary>
public sealed class GrupoModificadoresRepositoryEnMemoria(
    IContextoRestaurante? contexto = null,
    PlatilloRepositoryEnMemoria? platillos = null,
    VarianteRepositoryEnMemoria? variantes = null,
    OpcionModificadorRepositoryEnMemoria? opciones = null) : IGrupoModificadoresRepository
{
    private readonly Guid? _restauranteId = contexto?.RestauranteId;

    public List<GrupoModificadores> Grupos { get; } = new();

    public List<GrupoPlatillo> VinculosPlatillo { get; } = new();

    public List<GrupoVariante> VinculosVariante { get; } = new();

    public int GuardadosLlamados { get; private set; }

    private IEnumerable<GrupoModificadores> Visibles =>
        Grupos.Where(g => g.RestauranteId == _restauranteId && g.EliminadaEn is null);

    private IEnumerable<GrupoPlatillo> VinculosPlatilloVisibles =>
        VinculosPlatillo.Where(v => v.RestauranteId == _restauranteId && Visibles.Any(g => g.Id == v.GrupoId));

    private IEnumerable<GrupoVariante> VinculosVarianteVisibles =>
        VinculosVariante.Where(v => v.RestauranteId == _restauranteId && Visibles.Any(g => g.Id == v.GrupoId));

    private IEnumerable<Guid> PlatillosVigentes =>
        (platillos ?? throw SinDobles()).Platillos
            .Where(p => p.RestauranteId == _restauranteId && p.EliminadaEn is null).Select(p => p.Id);

    private IEnumerable<Variante> VariantesVigentes =>
        (variantes ?? throw SinDobles()).Variantes
            .Where(v => v.RestauranteId == _restauranteId && v.EliminadaEn is null);

    private static InvalidOperationException SinDobles() =>
        new("Calcular el uso de un grupo exige pasar los dobles de platillos y variantes al construir el repositorio.");

    private int Uso(Guid grupoId)
    {
        var vigentes = PlatillosVigentes.ToHashSet();
        var directos = VinculosPlatilloVisibles.Where(v => v.GrupoId == grupoId).Select(v => v.PlatilloId);
        var porVariante = VinculosVarianteVisibles.Where(v => v.GrupoId == grupoId)
            .Join(VariantesVigentes, v => v.VarianteId, variante => variante.Id, (_, variante) => variante.PlatilloId);
        return directos.Concat(porVariante).Where(vigentes.Contains).Distinct().Count();
    }

    // Opciones activas y no eliminadas del restaurante, contadas desde el doble de opciones (0 si no se pasa).
    private int OpcionesActivas(Guid grupoId) =>
        opciones?.Opciones.Count(o =>
            o.GrupoId == grupoId && o.Activa && o.RestauranteId == _restauranteId && o.EliminadaEn is null) ?? 0;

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

    public void Agregar(GrupoModificadores grupo) => Grupos.Add(grupo);

    public void AgregarVinculo(GrupoPlatillo vinculo) => VinculosPlatillo.Add(vinculo);

    public void AgregarVinculo(GrupoVariante vinculo) => VinculosVariante.Add(vinculo);

    public void QuitarVinculo(GrupoPlatillo vinculo) => VinculosPlatillo.Remove(vinculo);

    public void QuitarVinculo(GrupoVariante vinculo) => VinculosVariante.Remove(vinculo);

    public Task GuardarCambiosAsync(CancellationToken ct)
    {
        // Como la clave primaria de la base: un vínculo repetido no se guarda y se traduce a conflicto.
        if (VinculosPlatillo.GroupBy(v => (v.GrupoId, v.PlatilloId)).Any(g => g.Count() > 1)
            || VinculosVariante.GroupBy(v => (v.GrupoId, v.VarianteId)).Any(g => g.Count() > 1))
        {
            throw new ConflictoException(MensajesGrupo.YaVinculado);
        }

        GuardadosLlamados++;
        return Task.CompletedTask;
    }
}
