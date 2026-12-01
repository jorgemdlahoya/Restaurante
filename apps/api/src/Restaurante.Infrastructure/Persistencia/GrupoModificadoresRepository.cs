using Microsoft.EntityFrameworkCore;
using Npgsql;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.GruposModificadores;
using Restaurante.Domain.Menu;

namespace Restaurante.Infrastructure.Persistencia;

/// <summary>
/// Los filtros globales limitan todo al restaurante del contexto y excluyen los grupos eliminados. Los métodos de
/// lectura usan <c>AsNoTracking</c>; los demás (obtener, <c>…ParaModificar</c>) usan seguimiento para poder
/// quitar o editar y guardar con el mismo contexto.
/// </summary>
public sealed class GrupoModificadoresRepository(RestauranteDbContext contexto) : IGrupoModificadoresRepository
{
    // Clase con inicializador de miembros (no record con constructor): EF traduce la unión sólo así.
    private sealed class ParUso
    {
        public Guid GrupoId { get; init; }
        public Guid PlatilloId { get; init; }
    }

    /// <summary>
    /// Pares distintos (grupo, platillo no eliminado) por vínculo directo al platillo o por alguna de sus variantes no
    /// eliminadas. Es subconsulta SQL: el conteo por grupo no carga vínculos en memoria.
    /// </summary>
    private IQueryable<ParUso> ParesDeUso()
    {
        var directos = contexto.GruposPlatillo
            .Select(l => new ParUso { GrupoId = l.GrupoId, PlatilloId = l.PlatilloId });
        var porVariante = contexto.GruposVariante
            .Join(contexto.Variantes, l => l.VarianteId, v => v.Id, (l, v) => new ParUso { GrupoId = l.GrupoId, PlatilloId = v.PlatilloId });
        return directos.Union(porVariante)
            .Where(par => contexto.Platillos.Any(p => p.Id == par.PlatilloId));
    }

    public Task<GrupoModificadores?> ObtenerPorIdAsync(Guid id, CancellationToken ct) =>
        contexto.GruposModificadores.FirstOrDefaultAsync(g => g.Id == id, ct);

    public async Task<IReadOnlyList<GrupoConUso>> ListarConUsoAsync(CancellationToken ct)
    {
        var pares = ParesDeUso();
        var opciones = contexto.OpcionesModificador.Where(o => o.Activa);
        var filas = await contexto.GruposModificadores.AsNoTracking()
            .OrderBy(g => g.Nombre).ThenBy(g => g.Id)
            .Select(g => new
            {
                Grupo = g,
                Uso = pares.Count(par => par.GrupoId == g.Id),
                Opciones = opciones.Count(o => o.GrupoId == g.Id),
            })
            .ToListAsync(ct);
        return filas.Select(f => new GrupoConUso(f.Grupo, f.Uso, f.Opciones)).ToList();
    }

    public Task<int> ContarPlatillosQueLoUsanAsync(Guid grupoId, CancellationToken ct) =>
        ParesDeUso().CountAsync(par => par.GrupoId == grupoId, ct);

    public Task<int> ContarOpcionesActivasAsync(Guid grupoId, CancellationToken ct) =>
        contexto.OpcionesModificador.CountAsync(o => o.GrupoId == grupoId && o.Activa, ct);

    public Task<bool> ExisteNombreAsync(string nombreNormalizado, Guid? excluirId, CancellationToken ct) =>
        contexto.GruposModificadores.AnyAsync(
            g => g.NombreNormalizado == nombreNormalizado && (excluirId == null || g.Id != excluirId), ct);

    public async Task<bool> TieneVinculosAsync(Guid grupoId, CancellationToken ct) =>
        await contexto.GruposPlatillo.AnyAsync(l => l.GrupoId == grupoId, ct)
        || await contexto.GruposVariante.AnyAsync(l => l.GrupoId == grupoId, ct);

    public async Task<IReadOnlyList<GrupoConUso>> ListarDePlatilloAsync(Guid platilloId, CancellationToken ct)
    {
        var pares = ParesDeUso();
        var opciones = contexto.OpcionesModificador.Where(o => o.Activa);
        var filas = await contexto.GruposPlatillo.AsNoTracking()
            .Where(l => l.PlatilloId == platilloId)
            .Join(contexto.GruposModificadores, l => l.GrupoId, g => g.Id, (l, g) => new { l, g })
            .OrderBy(x => x.l.VinculadoEn).ThenBy(x => x.l.GrupoId)
            .Select(x => new
            {
                x.g,
                Uso = pares.Count(par => par.GrupoId == x.g.Id),
                Opciones = opciones.Count(o => o.GrupoId == x.g.Id),
            })
            .ToListAsync(ct);
        return filas.Select(f => new GrupoConUso(f.g, f.Uso, f.Opciones)).ToList();
    }

    public async Task<IReadOnlyList<GrupoDeVariante>> ListarDeVariantesAsync(
        IReadOnlyCollection<Guid> varianteIds, CancellationToken ct)
    {
        var ids = varianteIds.ToList();
        var pares = ParesDeUso();
        var opciones = contexto.OpcionesModificador.Where(o => o.Activa);
        var filas = await contexto.GruposVariante.AsNoTracking()
            .Where(l => ids.Contains(l.VarianteId))
            .Join(contexto.GruposModificadores, l => l.GrupoId, g => g.Id, (l, g) => new { l, g })
            .OrderBy(x => x.l.VinculadoEn).ThenBy(x => x.l.GrupoId).ThenBy(x => x.l.VarianteId)
            .Select(x => new
            {
                x.l.VarianteId,
                x.g,
                Uso = pares.Count(par => par.GrupoId == x.g.Id),
                Opciones = opciones.Count(o => o.GrupoId == x.g.Id),
            })
            .ToListAsync(ct);
        return filas.Select(f => new GrupoDeVariante(f.VarianteId, new GrupoConUso(f.g, f.Uso, f.Opciones))).ToList();
    }

    public async Task<IReadOnlyList<VinculoDeGrupoActivo>> ListarVinculosDeGruposActivosAsync(CancellationToken ct)
    {
        var opciones = contexto.OpcionesModificador.Where(o => o.Activa);
        var dePlatillo = await contexto.GruposPlatillo.AsNoTracking()
            .Join(contexto.GruposModificadores.Where(g => g.Activo), l => l.GrupoId, g => g.Id, (l, g) => new { l, g })
            .OrderBy(x => x.l.GrupoId).ThenBy(x => x.l.PlatilloId)
            .Select(x => new { x.l.PlatilloId, x.g, Opciones = opciones.Count(o => o.GrupoId == x.g.Id) })
            .ToListAsync(ct);
        var deVariante = await contexto.GruposVariante.AsNoTracking()
            .Join(contexto.GruposModificadores.Where(g => g.Activo), l => l.GrupoId, g => g.Id, (l, g) => new { l, g })
            .OrderBy(x => x.l.GrupoId).ThenBy(x => x.l.VarianteId)
            .Select(x => new { x.l.VarianteId, x.g, Opciones = opciones.Count(o => o.GrupoId == x.g.Id) })
            .ToListAsync(ct);
        return dePlatillo
            .Select(f => new VinculoDeGrupoActivo(f.PlatilloId, null, f.g, f.Opciones))
            .Concat(deVariante.Select(f => new VinculoDeGrupoActivo(null, f.VarianteId, f.g, f.Opciones)))
            .ToList();
    }

    public Task<GrupoPlatillo?> ObtenerVinculoPlatilloAsync(Guid grupoId, Guid platilloId, CancellationToken ct) =>
        contexto.GruposPlatillo.FirstOrDefaultAsync(l => l.GrupoId == grupoId && l.PlatilloId == platilloId, ct);

    public Task<GrupoVariante?> ObtenerVinculoVarianteAsync(Guid grupoId, Guid varianteId, CancellationToken ct) =>
        contexto.GruposVariante.FirstOrDefaultAsync(l => l.GrupoId == grupoId && l.VarianteId == varianteId, ct);

    public async Task<IReadOnlyList<GrupoPlatillo>> ListarVinculosDePlatilloParaModificarAsync(
        Guid platilloId, CancellationToken ct) =>
        await contexto.GruposPlatillo
            .Where(l => l.PlatilloId == platilloId)
            .OrderBy(l => l.VinculadoEn).ThenBy(l => l.GrupoId)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<GrupoVariante>> ListarVinculosDeVariantesParaModificarAsync(
        IReadOnlyCollection<Guid> varianteIds, CancellationToken ct)
    {
        var ids = varianteIds.ToList();
        return await contexto.GruposVariante
            .Where(l => ids.Contains(l.VarianteId))
            .OrderBy(l => l.VinculadoEn).ThenBy(l => l.GrupoId).ThenBy(l => l.VarianteId)
            .ToListAsync(ct);
    }

    public void Agregar(GrupoModificadores grupo) => contexto.GruposModificadores.Add(grupo);

    public void AgregarVinculo(GrupoPlatillo vinculo) => contexto.GruposPlatillo.Add(vinculo);

    public void AgregarVinculo(GrupoVariante vinculo) => contexto.GruposVariante.Add(vinculo);

    public void QuitarVinculo(GrupoPlatillo vinculo) => contexto.GruposPlatillo.Remove(vinculo);

    public void QuitarVinculo(GrupoVariante vinculo) => contexto.GruposVariante.Remove(vinculo);

    public async Task GuardarCambiosAsync(CancellationToken ct)
    {
        try
        {
            await contexto.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            if (pg.ConstraintName == GrupoModificadoresConfiguration.IndiceNombre)
            {
                throw new ConflictoCamposException(
                    new Dictionary<string, string[]> { ["nombre"] = [MensajesGrupo.NombreRepetido] });
            }

            if (pg.ConstraintName is GrupoPlatilloConfiguration.ClavePrimaria or GrupoVarianteConfiguration.ClavePrimaria)
            {
                throw new ConflictoException(MensajesGrupo.YaVinculado);
            }

            throw;
        }
    }
}
