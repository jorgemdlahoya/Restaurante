using Microsoft.EntityFrameworkCore;
using Npgsql;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Variantes;
using Restaurante.Domain.Menu;

namespace Restaurante.Infrastructure.Persistencia;

/// <summary>El filtro global limita todo al restaurante del contexto y excluye las variantes eliminadas.</summary>
public sealed class VarianteRepository(RestauranteDbContext contexto) : IVarianteRepository
{
    private const string IndiceSku = "ix_variantes_restaurante_sku";

    public Task<Variante?> ObtenerPorIdAsync(Guid id, CancellationToken ct) =>
        contexto.Variantes.FirstOrDefaultAsync(v => v.Id == id, ct);

    public async Task<IReadOnlyList<Variante>> ListarPorPlatilloAsync(Guid platilloId, CancellationToken ct) =>
        await contexto.Variantes.AsNoTracking()
            .Where(v => v.PlatilloId == platilloId)
            .OrderBy(v => v.Precio).ThenBy(v => v.Nombre).ThenBy(v => v.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Variante>> ListarParaModificarAsync(Guid platilloId, CancellationToken ct) =>
        await contexto.Variantes
            .Where(v => v.PlatilloId == platilloId)
            .OrderBy(v => v.Precio).ThenBy(v => v.Nombre).ThenBy(v => v.Id)
            .ToListAsync(ct);

    public Task<bool> ExisteNombreAsync(Guid platilloId, string nombreNormalizado, Guid? excluirId, CancellationToken ct) =>
        contexto.Variantes.AnyAsync(
            v => v.PlatilloId == platilloId && v.NombreNormalizado == nombreNormalizado
                && (excluirId == null || v.Id != excluirId), ct);

    public Task<bool> ExisteSkuAsync(string skuNormalizado, Guid? excluirId, CancellationToken ct) =>
        contexto.Variantes.AnyAsync(
            v => v.SkuNormalizado == skuNormalizado && (excluirId == null || v.Id != excluirId), ct);

    public Task<int> ContarPorPlatilloAsync(Guid platilloId, CancellationToken ct) =>
        contexto.Variantes.CountAsync(v => v.PlatilloId == platilloId, ct);

    public void Agregar(Variante variante) => contexto.Variantes.Add(variante);

    public async Task GuardarCambiosAsync(CancellationToken ct)
    {
        try
        {
            await contexto.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            var errores = pg.ConstraintName == IndiceSku
                ? new Dictionary<string, string[]> { ["sku"] = [MensajesVariante.SkuRepetido] }
                : new Dictionary<string, string[]> { ["nombre"] = [MensajesVariante.NombreRepetido] };
            throw new ConflictoCamposException(errores);
        }
    }
}
