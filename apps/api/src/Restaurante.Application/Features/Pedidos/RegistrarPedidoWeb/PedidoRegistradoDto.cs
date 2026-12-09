namespace Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;

/// <summary>Respuesta del registro: el número es el del día en la sucursal; el estado, siempre <c>PendienteConfirmacion</c> aquí.</summary>
public sealed record PedidoRegistradoDto(Guid Id, int Numero, string Estado, decimal Total);
