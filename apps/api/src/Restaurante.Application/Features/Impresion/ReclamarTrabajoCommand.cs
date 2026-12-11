using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Impresion;

namespace Restaurante.Application.Features.Impresion;

public sealed record ReclamarTrabajoCommand(Guid Id) : IRequest<TrabajoImpresionDto>;

/// <summary>
/// Reclama un trabajo para el dispositivo: pasa a <c>Enviado</c> a su nombre y suma un intento (021/RF-15); si ya era
/// suyo y vigente, lo devuelve sin cambios. Otro dispositivo con reclamo vigente o un trabajo ya impreso lanzan
/// <see cref="TrabajoNoDisponibleException"/> (409, RF-16); si otro reclamo se guardó antes (concurrencia optimista,
/// RNF-01) el otro ganó: 409 con el mismo mensaje, sin reintentar. Un trabajo de otra sucursal o de una estación que el
/// dispositivo no atiende no existe para él (404, RF-18).
/// </summary>
public sealed class ReclamarTrabajoHandler(
    ITrabajoImpresionRepository trabajos, IDispositivoActual dispositivo, IReloj reloj)
    : IRequestHandler<ReclamarTrabajoCommand, TrabajoImpresionDto>
{
    public async Task<TrabajoImpresionDto> Handle(ReclamarTrabajoCommand request, CancellationToken ct)
    {
        var trabajo = await ColaImpresion.ObtenerDelDispositivoAsync(trabajos, dispositivo, request.Id, ct);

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

        return TrabajoImpresionDto.Desde(trabajo);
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
