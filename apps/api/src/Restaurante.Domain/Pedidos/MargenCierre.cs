namespace Restaurante.Domain.Pedidos;

/// <summary>Margen tras el cierre en que aún se acepta terminar un pedido ya armado (015/RF-11).</summary>
public static class MargenCierre
{
    public static readonly TimeSpan Margen = TimeSpan.FromMinutes(30);

    /// <summary>Acepta si la sucursal está abierta ahora o lo estaba hace <see cref="Margen"/>.</summary>
    public static bool Acepta(bool abiertaAhora, bool abiertaHaceMargen) => abiertaAhora || abiertaHaceMargen;
}
