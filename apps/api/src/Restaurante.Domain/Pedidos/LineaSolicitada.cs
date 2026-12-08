namespace Restaurante.Domain.Pedidos;

/// <summary>Línea tal como la envía el cliente, con el precio unitario que vio en pantalla.</summary>
public sealed record LineaSolicitada(Guid VarianteId, IReadOnlyList<Guid> OpcionIds, int Cantidad, decimal PrecioUnitarioVisto);

/// <summary>Línea aceptada, con el precio unitario recalculado por el servidor.</summary>
public sealed record LineaValidada(VarianteOfrecida Variante, IReadOnlyList<OpcionOfrecida> Opciones, int Cantidad, decimal PrecioUnitario);
