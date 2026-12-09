using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Infrastructure.Persistencia;

/// <summary>Sólo agrega al contexto: el guardado lo hace <see cref="PedidoRepository"/> en la misma transacción.</summary>
public sealed class ConsentimientoRepository(RestauranteDbContext contexto) : IConsentimientoRepository
{
    public void Agregar(Consentimiento consentimiento) => contexto.Consentimientos.Add(consentimiento);
}
