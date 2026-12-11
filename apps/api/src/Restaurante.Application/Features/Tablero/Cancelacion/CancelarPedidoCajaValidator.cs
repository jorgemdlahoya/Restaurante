using FluentValidation;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Tablero.Cancelacion;

/// <summary>
/// Id no vacío; motivo presente y definido; con <see cref="MotivoCancelacion.Otro"/>, detalle recortado de 1 a
/// <see cref="Pedido.MaxMotivoCancelacion"/> caracteres; con otro motivo el detalle se ignora (018/RF-06).
/// </summary>
public sealed class CancelarPedidoCajaValidator : AbstractValidator<CancelarPedidoCajaCommand>
{
    public CancelarPedidoCajaValidator()
    {
        RuleFor(x => x.PedidoId).NotEmpty();

        RuleFor(x => x.Motivo)
            .NotNull().WithMessage("Elige el motivo de la cancelación")
            .IsInEnum().WithMessage("El motivo de la cancelación no es válido");

        RuleFor(x => (x.Detalle ?? string.Empty).Trim())
            .NotEmpty().WithMessage("Escribe el motivo")
            .MaximumLength(Pedido.MaxMotivoCancelacion)
            .WithMessage($"El motivo debe tener como máximo {Pedido.MaxMotivoCancelacion} caracteres")
            .OverridePropertyName(nameof(CancelarPedidoCajaCommand.Detalle))
            .When(x => x.Motivo == MotivoCancelacion.Otro);
    }
}
