using Microsoft.EntityFrameworkCore;
using Npgsql;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.OpcionesModificador;
using Restaurante.Domain.Menu;

namespace Restaurante.Infrastructure.Persistencia;

/// <summary>
/// Los filtros globales limitan todo al restaurante del contexto y excluyen las opciones eliminadas. La lista de
/// lectura usa <c>AsNoTracking</c>; obtener y <c>ListarParaModificar</c> usan seguimiento.
/// </summary>
public sealed class OpcionModificadorRepository(RestauranteDbContext contexto) : IOpcionModificadorRepository
{
    public Task<OpcionModificador?> ObtenerPorIdAsync(Guid id, CancellationToken ct) =>
        contexto.OpcionesModificador.FirstOrDefaultAsync(o => o.Id == id, ct);

    public async Task<IReadOnlyList<OpcionModificador>> ListarPorGrupoAsync(Guid grupoId, CancellationToken ct) =>
        await contexto.OpcionesModificador.AsNoTracking()
            .Where(o => o.GrupoId == grupoId)
            .OrderBy(o => o.Orden).ThenBy(o => o.Nombre).ThenBy(o => o.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<OpcionModificador>> ListarActivasDeGruposAsync(
        IReadOnlyCollection<Guid> grupoIds, CancellationToken ct)
    {
        if (grupoIds.Count == 0) return [];
        var ids = grupoIds.ToArray();
        return await contexto.OpcionesModificador.AsNoTracking()
            .Where(o => o.Activa && ids.Contains(o.GrupoId))
            .OrderBy(o => o.GrupoId).ThenBy(o => o.Orden).ThenBy(o => o.NombreNormalizado).ThenBy(o => o.Id)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<OpcionModificador>> ListarParaModificarAsync(Guid grupoId, CancellationToken ct) =>
        await contexto.OpcionesModificador
            .Where(o => o.GrupoId == grupoId)
            .OrderBy(o => o.Orden).ThenBy(o => o.Nombre).ThenBy(o => o.Id)
            .ToListAsync(ct);

    public Task<bool> ExisteNombreAsync(Guid grupoId, string nombreNormalizado, Guid? excluirId, CancellationToken ct) =>
        contexto.OpcionesModificador.AnyAsync(
            o => o.GrupoId == grupoId && o.NombreNormalizado == nombreNormalizado
                 && (excluirId == null || o.Id != excluirId), ct);

    public void Agregar(OpcionModificador opcion) => contexto.OpcionesModificador.Add(opcion);

    public async Task GuardarCambiosAsync(CancellationToken ct)
    {
        try
        {
            await contexto.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: OpcionModificadorConfiguration.IndiceNombre
        })
        {
            throw new ConflictoCamposException(
                new Dictionary<string, string[]> { ["nombre"] = [MensajesOpcion.NombreRepetido] });
        }
    }
}
