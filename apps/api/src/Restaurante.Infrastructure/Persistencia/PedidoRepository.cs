using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Impresion.Tickets;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Infrastructure.Persistencia;

/// <summary>
/// Los filtros globales limitan pedidos al restaurante y la sucursal del contexto (el middleware público los fija);
/// las consultas además acotan por la sucursal explícita. El número del día sale de <c>secuencias_pedido</c>.
/// </summary>
public sealed class PedidoRepository(RestauranteDbContext contexto) : IPedidoRepository
{
    public Task<Pedido?> ObtenerPorClaveAsync(Guid sucursalId, Guid clave, CancellationToken ct) =>
        contexto.Pedidos.AsNoTracking()
            .Include(p => p.Lineas).ThenInclude(l => l.Opciones)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.SucursalId == sucursalId && p.ClaveIdempotencia == clave, ct);

    public async Task<int> SiguienteNumeroAsync(Guid sucursalId, DateOnly fechaLocal, CancellationToken ct)
    {
        // La fila se crea si falta y el UPDATE la bloquea hasta el fin de la transacción: los números no se repiten.
        var conexion = (NpgsqlConnection)contexto.Database.GetDbConnection();
        if (conexion.State != System.Data.ConnectionState.Open)
        {
            await conexion.OpenAsync(ct);
        }

        var transaccion = (NpgsqlTransaction?)contexto.Database.CurrentTransaction?.GetDbTransaction();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO secuencias_pedido (sucursal_id, fecha_local, ultimo_numero)
            VALUES (@s, @f, 0) ON CONFLICT DO NOTHING;
            UPDATE secuencias_pedido SET ultimo_numero = ultimo_numero + 1
            WHERE sucursal_id = @s AND fecha_local = @f RETURNING ultimo_numero;
            """,
            conexion, transaccion);
        cmd.Parameters.AddWithValue("s", sucursalId);
        cmd.Parameters.AddWithValue("f", fechaLocal);
        return (int)(await cmd.ExecuteScalarAsync(ct))!;
    }

    public Task<Pedido?> ObtenerPorIdAsync(Guid id, CancellationToken ct) =>
        contexto.Pedidos.FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<int> ExpirarPendientesAsync(DateTimeOffset limite, CancellationToken ct) =>
        // El proceso en segundo plano no tiene contexto: recorre todos los restaurantes sin cargar nada.
        // Sólo toca pendientes, así que un pedido confirmado a la vez no se pisa; el UPDATE cambia su xmin y
        // una confirmación en curso sobre el mismo pedido choca por concurrencia (016/RF-12, RNF-02).
        contexto.Pedidos.IgnoreQueryFilters()
            .Where(p => p.Estado == EstadoPedido.PendienteConfirmacion && p.Canal == CanalPedido.Web && p.CreadoEn < limite)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Estado, EstadoPedido.Expirada), ct);

    public async Task<IReadOnlyList<Pedido>> ListarActivosAsync(IReadOnlyCollection<EstadoPedido> estados, CancellationToken ct)
    {
        // Los filtros globales acotan restaurante y sucursal del contexto; no se filtra por día a propósito (017/RF-01).
        var lista = estados.ToList();
        return await contexto.Pedidos.AsNoTracking()
            .Include(p => p.Lineas.OrderBy(l => l.Orden)).ThenInclude(l => l.Opciones.OrderBy(o => o.Orden))
            .AsSplitQuery()
            .Where(p => lista.Contains(p.Estado))
            .OrderBy(p => p.CreadoEn)
            .ToListAsync(ct);
    }

    private static readonly EstadoPedido[] EstadosConNombreRecordable =
        [EstadoPedido.Confirmada, EstadoPedido.EnPreparacion, EstadoPedido.ListaParaEntrega, EstadoPedido.Entregada];

    public Task<string?> ObtenerUltimoNombreAsync(Guid restauranteId, string telefono, CancellationToken ct) =>
        // Cualquier sucursal del restaurante: se ignoran los filtros globales y se acota el restaurante a mano.
        contexto.Pedidos.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.RestauranteId == restauranteId && p.TelefonoCliente == telefono
                && EstadosConNombreRecordable.Contains(p.Estado))
            .OrderByDescending(p => p.CreadoEn)
            .Select(p => (string?)p.NombreCliente)
            .FirstOrDefaultAsync(ct);

    public Task<int> ContarDeCanalDesdeAsync(string telefono, CanalPedido canal, DateTimeOffset desde, CancellationToken ct) =>
        // Los filtros globales acotan restaurante y sucursal del contexto.
        contexto.Pedidos.AsNoTracking()
            .CountAsync(p => p.TelefonoCliente == telefono && p.Canal == canal && p.CreadoEn > desde, ct);

    public Task<string> ObtenerZonaHorariaSucursalAsync(CancellationToken ct) =>
        // Sucursal sólo se filtra por restaurante: la sucursal del contexto se acota por id.
        contexto.Sucursales.AsNoTracking()
            .Where(s => s.Id == contexto.SucursalContextoId)
            .Select(s => s.ZonaHoraria)
            .SingleAsync(ct);

    public Task<DatosTicketSucursal> ObtenerDatosTicketSucursalAsync(CancellationToken ct) =>
        contexto.Sucursales.AsNoTracking()
            .Where(s => s.Id == contexto.SucursalContextoId)
            .Select(s => new DatosTicketSucursal(s.Nombre, s.ZonaHoraria))
            .SingleAsync(ct);

    public void DescartarCambios() => contexto.ChangeTracker.Clear();

    public void Agregar(Pedido pedido) => contexto.Pedidos.Add(pedido);

    public Task<T> EnTransaccionAsync<T>(Func<CancellationToken, Task<T>> trabajo, CancellationToken ct) =>
        // Con EnableRetryOnFailure las transacciones del usuario deben ir dentro de la estrategia de ejecución.
        contexto.Database.CreateExecutionStrategy().ExecuteAsync(async token =>
        {
            // Un reintento reejecuta el trabajo: se sueltan las entidades pendientes del intento anterior. Soltar (o
            // guardar un borrado) pierde los valores de sombra, como xmin: una entidad ya existente que el trabajo vuelva
            // a usar en un reintento debe releerse (p. ej. el carrito en CerrarPedidoWhatsAppHandler).
            DesengancharPendientes();
            await using var transaccion = await contexto.Database.BeginTransactionAsync(token);
            var resultado = await trabajo(token);
            await transaccion.CommitAsync(token);
            return resultado;
        }, ct);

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
            ConstraintName: PedidoConfiguration.IndiceClave
        })
        {
            // Se sueltan las entidades pendientes para no dejar el contexto sucio.
            DesengancharPendientes();
            throw new PedidoDuplicadoException();
        }
    }

    private void DesengancharPendientes()
    {
        foreach (var entrada in contexto.ChangeTracker.Entries()
                     .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList())
        {
            entrada.State = EntityState.Detached;
        }
    }
}
