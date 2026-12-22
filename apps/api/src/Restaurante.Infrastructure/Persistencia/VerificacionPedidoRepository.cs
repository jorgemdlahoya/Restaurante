using Microsoft.EntityFrameworkCore;
using Npgsql;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Infrastructure.Persistencia;

/// <summary>
/// Los filtros globales limitan las verificaciones al restaurante y la sucursal del contexto (016/RNF-03).
/// Comparte el <see cref="RestauranteDbContext"/> con <see cref="PedidoRepository"/>: guardar aquí guarda
/// también el pedido, y la concurrencia optimista usa <c>xmin</c> en ambas tablas (016/RNF-02).
/// </summary>
public sealed class VerificacionPedidoRepository(RestauranteDbContext contexto) : IVerificacionPedidoRepository
{
    public Task<VerificacionPedido?> ObtenerPorPedidoAsync(Guid pedidoId, CancellationToken ct) =>
        contexto.VerificacionesPedido.FirstOrDefaultAsync(v => v.PedidoId == pedidoId, ct);

    public void Agregar(VerificacionPedido verificacion) => contexto.VerificacionesPedido.Add(verificacion);

    public void RegistrarEnvio(EnvioCodigo envio) => contexto.EnviosCodigo.Add(envio);

    public Task<int> ContarEnviosRecientesAsync(string telefono, DateTimeOffset desde, CancellationToken ct)
    {
        // El límite es por restaurante (016/RF-11): se quita el filtro de sucursal y se acota a mano por el
        // restaurante del contexto; sin restaurante en el contexto no cuenta nada.
        var restauranteId = contexto.RestauranteActualId;
        return contexto.EnviosCodigo.IgnoreQueryFilters()
            .CountAsync(e => e.RestauranteId == restauranteId && e.Telefono == telefono && e.Exito && e.EnviadoEn >= desde, ct);
    }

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
            ConstraintName: VerificacionPedidoConfiguration.IndicePedido
        })
        {
            // Otra petición creó antes la verificación del mismo pedido (dos primeros reenvíos de un pedido de la 015):
            // es un choque de concurrencia; al recargar se encuentra la existente y se renueva.
            throw new ConflictoConcurrenciaException(ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: TrabajoImpresionConfiguration.IndicePedidoEstacion
                or TrabajoImpresionConfiguration.IndicePedidoEstacionEsperando
        })
        {
            // Otra confirmación del mismo pedido guardó antes sus trabajos de impresión (021/RF-12): choque de
            // concurrencia; al recargar el pedido ya está Confirmada y la respuesta es la coherente. Dos originales
            // pendientes violan también el índice de espera (030), y PostgreSQL puede informar cualquiera de los dos.
            throw new ConflictoConcurrenciaException(ex);
        }
    }

    /// <summary>
    /// Vacía el seguimiento del contexto (<c>ChangeTracker.Clear()</c>): las siguientes lecturas traen la versión
    /// actual de la base. Afecta también a los pedidos leídos con <see cref="PedidoRepository"/>.
    /// </summary>
    public void Recargar() => contexto.ChangeTracker.Clear();
}
