using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Impresion.Tickets;
using Restaurante.Domain.Impresion;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Impresion;

public sealed record ReclamarTrabajoCommand(Guid Id) : IRequest<TrabajoReclamadoDto>;

/// <summary>
/// Reclama un trabajo para el dispositivo: pasa a <c>Enviado</c> a su nombre y suma un intento (021/RF-15); si ya era
/// suyo y vigente, lo devuelve sin cambios. Otro dispositivo con reclamo vigente o un trabajo ya impreso lanzan
/// <see cref="TrabajoNoDisponibleException"/> (409, RF-16); si otro reclamo se guardó antes (concurrencia optimista,
/// RNF-01) el otro ganó: 409 con el mismo mensaje, sin reintentar. Un trabajo de otra sucursal o de una estación que el
/// dispositivo no atiende no existe para él (404, RF-18).
/// </summary>
/// <remarks>
/// 022: si el pedido está <c>Cancelada</c> o el trabajo ya <c>Descartado</c>, se descarta el trabajo (si procede) y se
/// lanza <see cref="PedidoCanceladoException"/> (409, RF-12, RF-13), antes de cualquier otra comprobación. Si no, el
/// ticket se arma y codifica con el ancho del dispositivo ANTES de reclamar y guardar: si armarlo falla, el trabajo no
/// queda <c>Enviado</c> sin que el teléfono tenga su ticket (RF-01, RF-02). Sólo se registran ids (RNF-02).
/// 030: el ticket de una reimpresión lleva la leyenda con la hora en que se pidió; el original, no (RF-18, RF-19).
/// </remarks>
public sealed class ReclamarTrabajoHandler(
    ITrabajoImpresionRepository trabajos, IPedidoRepository pedidos, IDispositivoActual dispositivo, IReloj reloj)
    : IRequestHandler<ReclamarTrabajoCommand, TrabajoReclamadoDto>
{
    public async Task<TrabajoReclamadoDto> Handle(ReclamarTrabajoCommand request, CancellationToken ct)
    {
        var trabajo = await ColaImpresion.ObtenerDelDispositivoAsync(trabajos, dispositivo, request.Id, ct);
        var pedido = await pedidos.ObtenerPorIdAsync(trabajo.PedidoId, ct)
            ?? throw new NoEncontradoException(MensajesColaImpresion.NoEncontrado);

        if (pedido.Estado == EstadoPedido.Cancelada || trabajo.Estado == EstadoTrabajoImpresion.Descartado)
        {
            await DescartarAsync(trabajo, ct);
            throw new PedidoCanceladoException();
        }

        var sucursal = await pedidos.ObtenerDatosTicketSucursalAsync(ct);
        var ticket = CodificadorEscPos.Codificar(
            GeneradorTicket.Armar(
                pedido, sucursal, trabajo.Estacion, dispositivo.Ancho,
                trabajo.EsReimpresion ? trabajo.CreadoEn : null));

        if (trabajo.Reclamar(dispositivo.Id, reloj.Ahora))
        {
            try
            {
                await trabajos.GuardarCambiosAsync(ct);
            }
            catch (ConflictoConcurrenciaException)
            {
                throw new ConflictoException(new TrabajoNoDisponibleException().Message);
            }
        }

        return TrabajoReclamadoDto.Desde(trabajo, ticket);
    }

    /// <summary>
    /// Deja el trabajo <c>Descartado</c> si procede. Si otro reclamo lo cambió a la vez (xmin), la respuesta sigue
    /// siendo la de cancelación: el pedido está cancelado de todos modos.
    /// </summary>
    private async Task DescartarAsync(TrabajoImpresion trabajo, CancellationToken ct)
    {
        if (!trabajo.Descartar(reloj.Ahora))
        {
            return;
        }

        try
        {
            await trabajos.GuardarCambiosAsync(ct);
        }
        catch (ConflictoConcurrenciaException)
        {
            // Sin acción: el 409 de cancelación se responde igual.
        }
    }
}

internal static class ColaImpresion
{
    /// <summary>
    /// Trabajo de la sucursal del contexto (filtro del repositorio) de una estación que el dispositivo atiende; si no,
    /// <see cref="NoEncontradoException"/> (Art. 12.5).
    /// </summary>
    public static async Task<TrabajoImpresion> ObtenerDelDispositivoAsync(
        ITrabajoImpresionRepository trabajos, IDispositivoActual dispositivo, Guid id, CancellationToken ct)
    {
        var trabajo = await trabajos.ObtenerPorIdAsync(id, ct);
        if (trabajo is null || (trabajo.Estacion & dispositivo.Estaciones) == EstacionImpresion.Ninguna)
        {
            throw new NoEncontradoException(MensajesColaImpresion.NoEncontrado);
        }

        return trabajo;
    }
}
