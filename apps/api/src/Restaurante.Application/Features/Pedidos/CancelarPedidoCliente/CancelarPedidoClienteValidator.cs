using FluentValidation;

namespace Restaurante.Application.Features.Pedidos.CancelarPedidoCliente;

/// <summary>Id del pedido no vacío (018/RF-15).</summary>
public sealed class CancelarPedidoClienteValidator : AbstractValidator<CancelarPedidoClienteCommand>
{
    public CancelarPedidoClienteValidator()
    {
        RuleFor(x => x.PedidoId).NotEmpty();
    }
}
