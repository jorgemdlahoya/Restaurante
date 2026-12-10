using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Pedidos.ObtenerPedidoPublico;

/// <summary>
/// Arma el <see cref="PedidoPublicoDto"/> con el estado efectivo a la hora actual; lo comparten la consulta del pedido
/// (016/RF-15) y la cancelación del cliente (018/RF-15), que responden lo mismo.
/// </summary>
internal static class PedidoPublicoMapeo
{
    private const int DigitosTerminacion = 4;

    public static async Task<PedidoPublicoDto> AsDtoAsync(
        Pedido pedido, DateTimeOffset ahora, IVerificacionPedidoRepository verificaciones, CancellationToken ct)
    {
        var estado = pedido.EstadoEfectivo(ahora);

        VerificacionPublicaDto? publica = null;
        if (estado == EstadoPedido.PendienteConfirmacion
            && await verificaciones.ObtenerPorPedidoAsync(pedido.Id, ct) is { } v)
        {
            publica = new VerificacionPublicaDto(v.VenceEn, v.IntentosRestantes, v.ReenviosDisponibles, v.UltimoEnvioFallido);
        }

        var telefono = pedido.TelefonoCliente;
        var terminacion = telefono.Length <= DigitosTerminacion ? telefono : telefono[^DigitosTerminacion..];
        return new PedidoPublicoDto(pedido.Numero, estado.ToString(), pedido.Total, terminacion, publica);
    }
}
