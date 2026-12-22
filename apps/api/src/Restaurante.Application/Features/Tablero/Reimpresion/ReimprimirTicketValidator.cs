using FluentValidation;
using Restaurante.Domain.Impresion;

namespace Restaurante.Application.Features.Tablero.Reimpresion;

/// <summary>Id no vacío y estación presente, sólo Mostrador o sólo Cocina (030/RF-04).</summary>
public sealed class ReimprimirTicketValidator : AbstractValidator<ReimprimirTicketCommand>
{
    public ReimprimirTicketValidator()
    {
        RuleFor(x => x.PedidoId).NotEmpty();

        // Sin IsInEnum: con [Flags] admitiría la combinación Mostrador|Cocina.
        RuleFor(x => x.Estacion)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Elige la estación")
            .Must(e => e is EstacionImpresion.Mostrador or EstacionImpresion.Cocina)
            .WithMessage("La estación debe ser Mostrador o Cocina");
    }
}
