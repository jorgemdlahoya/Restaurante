namespace Restaurante.Application.Features.Tablero.Reimpresion;

/// <summary>Respuesta de la reimpresión: el trabajo creado, su pedido y su estación (030/RF-01).</summary>
public sealed record ReimpresionDto(Guid TrabajoId, Guid PedidoId, string Estacion);
