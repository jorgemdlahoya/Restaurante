using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Tablero.Acciones;

/// <summary>
/// Ejecutor común de las cuatro acciones del tablero (017/RF-06, RF-07, RF-13, RF-14). Carga el pedido del
/// restaurante y la sucursal del contexto (inexistente: 404), aplica la transición y, sólo si cambió el estado o el
/// pago, guarda y avisa <see cref="TipoCambioTablero.Actualizado"/>. Ante un
/// <see cref="ConflictoConcurrenciaException"/> descarta los cambios, recarga y reaplica una vez (la idempotencia de
/// la transición da la respuesta correcta si otro hizo lo mismo); un segundo conflicto responde 409 (017/RNF-05).
/// </summary>
/// <exception cref="NoEncontradoException">El pedido no existe en el restaurante y la sucursal del contexto.</exception>
/// <exception cref="ConflictoException">El pedido siguió cambiando tras el reintento.</exception>
public sealed class AccionTablero(
    IPedidoRepository pedidos, INotificadorTablero notificador, ILogger<AccionTablero> logger)
{
    public const string MensajeConflicto = "El pedido cambió. Actualiza el tablero";

    private const int MaxIntentos = 2;

    public async Task<AccionTableroDto> EjecutarAsync(Guid pedidoId, Action<Pedido> transicion, CancellationToken ct)
    {
        var (pedido, _) = await AplicarAsync(pedidoId, transicion, ct);
        return Dto(pedido);
    }

    /// <summary>
    /// Carga, transición, guardado con un reintento y aviso <see cref="TipoCambioTablero.Actualizado"/>, como
    /// <see cref="EjecutarAsync"/>, pero devuelve el pedido y si cambió (se guardó y avisó) para que el llamador haga
    /// lo suyo sólo tras un cambio real (018/RF-10). Una transición que lanza en la recarga (p. ej. otro cajero ya
    /// canceló) propaga su excepción (018/RNF-05).
    /// </summary>
    public async Task<(Pedido Pedido, bool Cambio)> AplicarAsync(
        Guid pedidoId, Action<Pedido> transicion, CancellationToken ct)
    {
        for (var intento = 1; ; intento++)
        {
            var pedido = await pedidos.ObtenerPorIdAsync(pedidoId, ct)
                ?? throw new NoEncontradoException("Pedido no encontrado");
            var (estado, pagado) = (pedido.Estado, pedido.Pagado);

            transicion(pedido);

            if (pedido.Estado == estado && pedido.Pagado == pagado)
            {
                return (pedido, false);
            }

            try
            {
                await pedidos.GuardarCambiosAsync(ct);
            }
            catch (ConflictoConcurrenciaException)
            {
                pedidos.DescartarCambios();
                if (intento >= MaxIntentos)
                {
                    throw new ConflictoException(MensajeConflicto);
                }

                continue;
            }

            await AvisarAsync(pedido);
            return (pedido, true);
        }
    }

    /// <summary>
    /// Avisa a los tableros de la sucursal del pedido, ya guardado. Sin el token de la petición: el cambio ya
    /// ocurrió. Un fallo del aviso no cambia la respuesta (017/RF-20): se registra sólo el id del pedido.
    /// </summary>
    private async Task AvisarAsync(Pedido pedido)
    {
        try
        {
            await notificador.PedidoCambioAsync(
                pedido.RestauranteId, pedido.SucursalId, pedido.Id, TipoCambioTablero.Actualizado, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo avisar al tablero del pedido {PedidoId}", pedido.Id);
        }
    }

    private static AccionTableroDto Dto(Pedido pedido) =>
        new(pedido.Id, pedido.Estado.ToString(), pedido.Pagado, pedido.PagadoEn);
}
