namespace Restaurante.Domain.Pedidos;

/// <summary>Diferencia entre lo que el cliente vio y lo que el servidor puede servir.
/// <c>Tipo</c> es <c>"quitada"</c> o <c>"precio"</c>; <c>Indice</c> es el de la línea solicitada.</summary>
public sealed record CambioPedido(int Indice, string Tipo, decimal? PrecioAnterior, decimal? PrecioNuevo);

public sealed record ResultadoValidacion(IReadOnlyList<LineaValidada> Lineas, IReadOnlyList<CambioPedido> Cambios, decimal Total);
