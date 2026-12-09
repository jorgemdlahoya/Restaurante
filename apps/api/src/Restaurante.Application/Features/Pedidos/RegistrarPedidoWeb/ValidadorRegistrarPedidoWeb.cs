using FluentValidation;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;

/// <summary>Forma del pedido y reglas del cliente (015/RF-02, RF-03, RF-08); las del menú las aplica <c>ValidadorPedido</c>.</summary>
public sealed class ValidadorRegistrarPedidoWeb : AbstractValidator<RegistrarPedidoWebCommand>
{
    public const int CantidadMinima = 1;
    public const int CantidadMaxima = 99;

    public ValidadorRegistrarPedidoWeb()
    {
        RuleFor(x => x.Nombre).Custom((nombre, contexto) =>
        {
            foreach (var error in NombreCliente.Errores(nombre))
            {
                contexto.AddFailure(error);
            }
        });

        RuleFor(x => x.Telefono)
            .Must(t => TelefonoMexico.Normalizar(t) is not null)
            .WithMessage(TelefonoMexico.Mensaje);

        RuleFor(x => x.Consentimiento)
            .Must(c => c == true)
            .WithMessage(MensajesPedido.SinConsentimiento);

        RuleFor(x => x.ClaveIdempotencia)
            .Must(c => c is { } clave && clave != Guid.Empty)
            .WithMessage(MensajesPedido.ClaveObligatoria);

        RuleFor(x => x.Lineas)
            .Must(l => l is { Count: > 0 })
            .WithMessage(MensajesPedido.SinLineas);

        RuleForEach(x => x.Lineas).NotNull().WithMessage(MensajesPedido.LineaNula);

        RuleForEach(x => x.Lineas).ChildRules(linea =>
        {
            linea.RuleFor(l => l.VarianteId).NotNull().WithMessage(MensajesPedido.VarianteObligatoria);
            linea.RuleFor(l => l.Cantidad)
                .Must(c => c is >= CantidadMinima and <= CantidadMaxima)
                .WithMessage(MensajesPedido.CantidadFueraDeRango);
            linea.RuleFor(l => l.PrecioUnitario).NotNull().WithMessage(MensajesPedido.PrecioObligatorio);
        }).When(x => x.Lineas is not null);

        RuleFor(x => x.Lineas)
            .Must(l => !HayRepetidas(l!))
            .WithMessage(MensajesPedido.LineasRepetidas)
            .When(x => x.Lineas is { Count: > 1 } && x.Lineas.All(l => l is not null));
    }

    /// <summary>Misma variante con las mismas opciones, sin importar su orden.</summary>
    private static bool HayRepetidas(IReadOnlyList<LineaPedidoComando> lineas) =>
        lineas.GroupBy(l => Configuracion(l)).Any(g => g.Count() > 1);

    private static string Configuracion(LineaPedidoComando linea) =>
        $"{linea.VarianteId}|{string.Join(',', (linea.OpcionIds ?? []).Order())}";
}
