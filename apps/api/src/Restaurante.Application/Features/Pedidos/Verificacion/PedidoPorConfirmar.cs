using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Pedidos.Verificacion;

/// <summary>
/// Reglas comunes de la confirmación y el reenvío del código (016/RF-13, RF-14, RNF-02): pedido del contexto,
/// estado pendiente y vigente, y repetición ante conflictos de concurrencia.
/// </summary>
public static class PedidoPorConfirmar
{
    /// <summary>Recargas permitidas tras un conflicto de concurrencia antes de responder «Inténtalo de nuevo».</summary>
    public const int MaxRecargas = 3;

    /// <exception cref="NoEncontradoException">El pedido no existe en el restaurante y la sucursal del contexto.</exception>
    public static async Task<Pedido> ObtenerAsync(IPedidoRepository pedidos, Guid pedidoId, CancellationToken ct) =>
        await pedidos.ObtenerPorIdAsync(pedidoId, ct)
            ?? throw new NoEncontradoException(MensajesVerificacion.PedidoNoEncontrado);

    /// <summary>
    /// Exige un pedido en <c>PendienteConfirmacion</c> dentro de su plazo. <c>Expirada</c> responde «Tu pedido expiró»;
    /// cualquier otro estado (también <c>Confirmada</c>: quien lo admita lo trata antes), «Este pedido ya no se puede
    /// confirmar» (o <paramref name="mensajeOtroEstado"/>, p. ej. «Este pedido ya no se puede cancelar» en 018); un
    /// pendiente vencido se expira, se guarda y responde «Tu pedido expiró».
    /// </summary>
    /// <exception cref="ConflictoException">El pedido no admite confirmación ni códigos nuevos.</exception>
    /// <exception cref="ConflictoConcurrenciaException">Otro proceso cambió el pedido mientras se expiraba.</exception>
    public static async Task ExigirPendienteAsync(
        Pedido pedido, DateTimeOffset ahora, IVerificacionPedidoRepository verificaciones, CancellationToken ct,
        string mensajeOtroEstado = MensajesVerificacion.NoSePuedeConfirmar)
    {
        switch (pedido.Estado)
        {
            case EstadoPedido.Expirada:
                throw new ConflictoException(MensajesVerificacion.PedidoExpirado);
            case not EstadoPedido.PendienteConfirmacion:
                throw new ConflictoException(mensajeOtroEstado);
        }

        if (pedido.VencioConfirmacion(ahora))
        {
            pedido.Expirar();
            await verificaciones.GuardarCambiosAsync(ct);
            throw new ConflictoException(MensajesVerificacion.PedidoExpirado);
        }
    }

    /// <summary>
    /// Ejecuta <paramref name="intento"/>; ante un conflicto de concurrencia descarta lo leído (pedido y verificación) y lo
    /// repite hasta <see cref="MaxRecargas"/> veces; después, 409 «Inténtalo de nuevo».
    /// </summary>
    public static async Task<T> ConRecargasAsync<T>(IVerificacionPedidoRepository verificaciones, Func<Task<T>> intento)
    {
        for (var recargas = 0; ; recargas++)
        {
            try
            {
                return await intento();
            }
            catch (ConflictoConcurrenciaException) when (recargas < MaxRecargas)
            {
                verificaciones.Recargar();
            }
            catch (ConflictoConcurrenciaException)
            {
                throw new ConflictoException(MensajesVerificacion.IntentaloDeNuevo);
            }
        }
    }
}
