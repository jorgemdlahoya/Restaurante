using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Pedidos.Verificacion;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Pedidos.ConfirmarPedidoWeb;

/// <summary>
/// Confirma el pedido web con su código. Orden: pedido del contexto (404) → <c>Confirmada</c> (200 sin cambiar nada) →
/// <c>Expirada</c> u otro estado (409) → vencido (lo expira, guarda y 409) → sin verificación o código agotado
/// (409 «Pide un código nuevo») → verificar: correcto confirma y guarda pedido y verificación juntos (200); incorrecto
/// guarda el intento y responde 400; vencido responde 409 sin descontar (016/RF-05..RF-08, RF-13, RF-14).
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
    IReloj reloj)
    : IRequestHandler<ConfirmarPedidoWebCommand, PedidoConfirmadoDto>
{
    public const int MaxRecargas = 3;

    public async Task<PedidoConfirmadoDto> Handle(ConfirmarPedidoWebCommand request, CancellationToken cancellationToken)
    {
        for (var recargas = 0; ; recargas++)
        {
            try
            {
                return await IntentarAsync(request.PedidoId, request.Codigo!, cancellationToken);
            }
            catch (ConflictoConcurrenciaException) when (recargas < MaxRecargas)
            {
                // Descarta lo leído (pedido y verificación) para repetir con la versión actual de la base.
                verificaciones.Recargar();
            }
            catch (ConflictoConcurrenciaException)
            {
                throw new ConflictoException(MensajesVerificacion.IntentaloDeNuevo);
            }
        }
    }

    private async Task<PedidoConfirmadoDto> IntentarAsync(Guid pedidoId, string codigo, CancellationToken ct)
    {
        var ahora = reloj.Ahora;
        var pedido = await pedidos.ObtenerPorIdAsync(pedidoId, ct)
            ?? throw new NoEncontradoException(MensajesVerificacion.PedidoNoEncontrado);

        switch (pedido.Estado)
        {
            case EstadoPedido.Confirmada:
                return Dto(pedido);
            case EstadoPedido.Expirada:
                throw new ConflictoException(MensajesVerificacion.PedidoExpirado);
            case not EstadoPedido.PendienteConfirmacion:
                throw new ConflictoException(MensajesVerificacion.NoSePuedeConfirmar);
        }

        if (pedido.VencioConfirmacion(ahora))
        {
            pedido.Expirar();
            await verificaciones.GuardarCambiosAsync(ct);
            throw new ConflictoException(MensajesVerificacion.PedidoExpirado);
        }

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
                await verificaciones.GuardarCambiosAsync(ct);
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
