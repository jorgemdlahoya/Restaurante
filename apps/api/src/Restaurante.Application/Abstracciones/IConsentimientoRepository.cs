using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Abstracciones;

/// <summary>Se guarda junto con el pedido en el mismo <c>GuardarCambiosAsync</c> del <see cref="IPedidoRepository"/>.</summary>
public interface IConsentimientoRepository
{
    void Agregar(Consentimiento consentimiento);
}
