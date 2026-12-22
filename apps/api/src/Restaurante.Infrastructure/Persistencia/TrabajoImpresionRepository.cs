using Microsoft.EntityFrameworkCore;
using Npgsql;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Impresion;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Infrastructure.Persistencia;

/// <summary>Los filtros globales acotan restaurante y sucursal (021/RNF-03).</summary>
public sealed class TrabajoImpresionRepository(RestauranteDbContext contexto) : ITrabajoImpresionRepository
{
    public async Task<IReadOnlyList<TrabajoImpresion>> ListarPorEstacionesAsync(
        EstacionImpresion estaciones, CancellationToken ct)
    {
        // Las estaciones se comparan como valores sueltos (Mostrador, Cocina): se evita traducir operaciones de bits.
        var buscadas = new List<EstacionImpresion>();
        foreach (var e in new[] { EstacionImpresion.Mostrador, EstacionImpresion.Cocina })
        {
            if (estaciones.HasFlag(e))
            {
                buscadas.Add(e);
            }
        }

        // 022/RF-11: ni los Descartado ni los de un pedido Cancelada (los filtros globales acotan la sucursal).
        return await contexto.TrabajosImpresion.AsNoTracking()
            .Where(t => t.Estado != EstadoTrabajoImpresion.Impreso && t.Estado != EstadoTrabajoImpresion.Descartado
                && buscadas.Contains(t.Estacion)
                && contexto.Pedidos.Any(p => p.Id == t.PedidoId && p.Estado != EstadoPedido.Cancelada))
            .OrderBy(t => t.CreadoEn).ThenBy(t => t.Id)
            .ToListAsync(ct);
    }

    public Task<TrabajoImpresion?> ObtenerPorIdAsync(Guid id, CancellationToken ct) =>
        contexto.TrabajosImpresion.FirstOrDefaultAsync(t => t.Id == id, ct);

    public async Task<IReadOnlyList<TrabajoImpresion>> ListarPorPedidoAsync(
        Guid pedidoId, EstacionImpresion estacion, CancellationToken ct) =>
        await contexto.TrabajosImpresion
            .Where(t => t.PedidoId == pedidoId && t.Estacion == estacion)
            .OrderBy(t => t.CreadoEn).ThenBy(t => t.Id)
            .ToListAsync(ct);

    public void Agregar(TrabajoImpresion trabajo) => contexto.TrabajosImpresion.Add(trabajo);

    public async Task GuardarCambiosAsync(CancellationToken ct)
    {
        try
        {
            await contexto.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConflictoConcurrenciaException(ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: TrabajoImpresionConfiguration.IndicePedidoEstacionEsperando
        })
        {
            // Otra petición guardó antes un trabajo del mismo pedido y estación (030/RF-09).
            throw new TrabajoEsperandoException(ex);
        }
    }
}
