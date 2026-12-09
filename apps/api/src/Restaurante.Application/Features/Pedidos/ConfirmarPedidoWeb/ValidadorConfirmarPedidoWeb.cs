using FluentValidation;
using Restaurante.Application.Features.Pedidos.Verificacion;

namespace Restaurante.Application.Features.Pedidos.ConfirmarPedidoWeb;

/// <summary>
/// Forma del código (016/RF-06): exactamente 4 dígitos ASCII. Se comprueba antes del handler, así que un código mal
/// formado no cuenta como intento.
/// </summary>
public sealed class ValidadorConfirmarPedidoWeb : AbstractValidator<ConfirmarPedidoWebCommand>
{
    public const int Longitud = 4;

    public ValidadorConfirmarPedidoWeb()
    {
        RuleFor(x => x.Codigo)
            .Must(EsCodigo)
            .WithMessage(MensajesVerificacion.CodigoSinFormato);
    }

    // Sin Regex ni char.IsDigit: "\d" y IsDigit aceptan dígitos de otros sistemas (p. ej. "١٢٣٤").
    private static bool EsCodigo(string? codigo) =>
        codigo is { Length: Longitud } && codigo.All(c => c is >= '0' and <= '9');
}
