using FluentValidation;
using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Impresion;

namespace Restaurante.Application.Features.Impresion;

/// <summary><c>Impreso</c> es obligatorio; es anulable para que su ausencia sea un 400 por campo y no un <c>false</c>.</summary>
public sealed record InformarResultadoTrabajoCommand(Guid Id, bool? Impreso) : IRequest<TrabajoImpresionDto>;

public sealed class InformarResultadoTrabajoValidator : AbstractValidator<InformarResultadoTrabajoCommand>
{
    public InformarResultadoTrabajoValidator() =>
        RuleFor(x => x.Impreso)
            .NotNull().WithMessage(MensajesColaImpresion.ImpresoObligatorio)
            .OverridePropertyName("impreso");
}

/// <summary>
/// Registra el resultado del dispositivo que tiene el trabajo <c>Enviado</c>: <c>Impreso</c> o <c>Fallido</c>
/// (021/RF-17); repetir el mismo resultado no cambia nada. Si el trabajo no está reclamado por este dispositivo lanza
/// <see cref="TrabajoNoReclamadoException"/> (409), también si otro lo reclamó mientras se guardaba. Un trabajo ajeno
/// (otra sucursal o estación) responde 404 (RF-18).
/// </summary>
public sealed class InformarResultadoTrabajoHandler(
    ITrabajoImpresionRepository trabajos, IDispositivoActual dispositivo, IReloj reloj)
    : IRequestHandler<InformarResultadoTrabajoCommand, TrabajoImpresionDto>
{
    public async Task<TrabajoImpresionDto> Handle(InformarResultadoTrabajoCommand request, CancellationToken ct)
    {
        var trabajo = await ColaImpresion.ObtenerDelDispositivoAsync(trabajos, dispositivo, request.Id, ct);

        if (trabajo.InformarResultado(dispositivo.Id, request.Impreso!.Value, reloj.Ahora))
        {
            try
            {
                await trabajos.GuardarCambiosAsync(ct);
            }
            catch (ConflictoConcurrenciaException)
            {
                throw new ConflictoException(new TrabajoNoReclamadoException().Message);
            }
        }

        return TrabajoImpresionDto.Desde(trabajo);
    }
}
