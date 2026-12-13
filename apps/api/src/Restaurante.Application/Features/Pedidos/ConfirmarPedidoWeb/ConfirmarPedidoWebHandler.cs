using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Impresion;
using Restaurante.Application.Features.Pedidos.Verificacion;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Pedidos.ConfirmarPedidoWeb;

/// <summary>
/// Confirma el pedido web con su código. Orden: pedido del contexto (404) → <c>Confirmada</c> (200 sin cambiar nada) →
/// <c>Expirada</c> u otro estado (409) → vencido (lo expira, guarda y 409) → sin verificación o código agotado
/// (409 «Pide un código nuevo») → verificar: correcto confirma y guarda pedido y verificación juntos (200); incorrecto
/// guarda el intento y responde 400; vencido responde 409 sin descontar (016/RF-05..RF-08, RF-13, RF-14).
/// Sólo la confirmación que pasa de <c>PendienteConfirmacion</c> a <c>Confirmada</c>, ya guardada, avisa
/// <see cref="TipoCambioTablero.Nuevo"/> a los tableros de la sucursal del pedido (017/RF-18). En esa misma transición
/// agrega los trabajos de impresión (uno por estación atendida) junto con el pedido, en una sola transacción, y,
/// ya guardado, avisa a la cola de impresión si se creó alguno (021/RF-10..RF-12, RF-19, RF-20).
/// Ante un conflicto de concurrencia recarga y repite todo hasta <see cref="MaxRecargas"/> veces; después, 409
/// «Inténtalo de nuevo» (016/RNF-02). Si al repetir el pedido ya está <c>Expirada</c> o <c>Confirmada</c>, el orden de
/// arriba da la respuesta coherente con lo que quedó guardado.
/// </summary>
/// <remarks>
/// Todo se guarda con <see cref="IVerificacionPedidoRepository.GuardarCambiosAsync"/>: comparte el contexto con
/// <see cref="IPedidoRepository"/> (guarda también el pedido) y es el que traduce los choques de concurrencia a
/// <see cref="ConflictoConcurrenciaException"/>, también cuando el pedido no tiene verificación.
/// </remarks>
/// <exception cref="NoEncontradoException">El pedido no existe en el restaurante y la sucursal del contexto.</exception>
/// <exception cref="CodigoIncorrectoException">El código no coincide; el intento ya quedó guardado.</exception>
/// <exception cref="ConflictoException">El pedido o el código no admiten la confirmación, o la concurrencia no cede.</exception>
public sealed class ConfirmarPedidoWebHandler(
    IPedidoRepository pedidos,
    IVerificacionPedidoRepository verificaciones,
    IReloj reloj,
    CreadorTrabajosImpresion trabajosImpresion,
    AvisosPedidoConfirmado avisos)
    : IRequestHandler<ConfirmarPedidoWebCommand, PedidoConfirmadoDto>
{
    public const int MaxRecargas = PedidoPorConfirmar.MaxRecargas;

    public Task<PedidoConfirmadoDto> Handle(ConfirmarPedidoWebCommand request, CancellationToken cancellationToken) =>
        PedidoPorConfirmar.ConRecargasAsync(
            verificaciones, () => IntentarAsync(request.PedidoId, request.Codigo!, cancellationToken));

    private async Task<PedidoConfirmadoDto> IntentarAsync(Guid pedidoId, string codigo, CancellationToken ct)
    {
        var ahora = reloj.Ahora;
        var pedido = await PedidoPorConfirmar.ObtenerAsync(pedidos, pedidoId, ct);
        if (pedido.Estado == EstadoPedido.Confirmada)
        {
            return Dto(pedido);
        }

        await PedidoPorConfirmar.ExigirPendienteAsync(pedido, ahora, verificaciones, ct);

        // Pedidos de la 015 sin verificación y códigos ya agotados: cualquier código pide uno nuevo (RF-07).
        var verificacion = await verificaciones.ObtenerPorPedidoAsync(pedido.Id, ct);
        if (verificacion is null || verificacion.Agotado)
        {
            throw new ConflictoException(MensajesVerificacion.PideCodigoNuevo);
        }

        var resultado = verificacion.Verificar(codigo, ahora);
        switch (resultado.Tipo)
        {
            case TipoResultadoVerificacion.Correcto:
                pedido.Confirmar();
                // Sólo en la transición real (el 200 de un pedido ya confirmado sale antes): jobs y pedido, juntos (021/RF-10..RF-12).
                var trabajosCreados = await trabajosImpresion.AgregarAsync(pedido, ct);
                await verificaciones.GuardarCambiosAsync(ct);
                await avisos.AvisarAsync(pedido, trabajosCreados.Count > 0);
                return Dto(pedido);
            case TipoResultadoVerificacion.Incorrecto:
                await verificaciones.GuardarCambiosAsync(ct);
                throw new CodigoIncorrectoException(
                    MensajesVerificacion.CodigoIncorrecto(resultado.IntentosRestantes), resultado.IntentosRestantes);
            case TipoResultadoVerificacion.Agotado:
                // Antes de verificar quedaban intentos: éste fue el tercer fallo y lo dejó inválido.
                await verificaciones.GuardarCambiosAsync(ct);
                throw new CodigoIncorrectoException(MensajesVerificacion.CodigoAgotado, 0);
            case TipoResultadoVerificacion.Vencido:
                throw new ConflictoException(MensajesVerificacion.CodigoVencido);
            default:
                throw new System.Diagnostics.UnreachableException($"Resultado de verificación no previsto: {resultado.Tipo}");
        }
    }

    private static PedidoConfirmadoDto Dto(Pedido pedido) => new(pedido.Numero, pedido.Estado.ToString());
}
