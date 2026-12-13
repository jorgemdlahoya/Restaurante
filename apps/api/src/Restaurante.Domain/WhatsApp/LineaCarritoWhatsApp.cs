namespace Restaurante.Domain.WhatsApp;

/// <summary>Línea de un carrito de WhatsApp: una variante y su cantidad (024/RF-07).</summary>
public sealed class LineaCarritoWhatsApp
{
    // Requerido por EF Core.
    private LineaCarritoWhatsApp() { }

    internal LineaCarritoWhatsApp(Guid carritoId, Guid varianteId, int cantidad, int orden)
    {
        Id = Guid.NewGuid();
        CarritoId = carritoId;
        VarianteId = varianteId;
        Cantidad = cantidad;
        Orden = orden;
    }

    public Guid Id { get; private set; }
    public Guid CarritoId { get; private set; }
    public Guid VarianteId { get; private set; }
    public int Cantidad { get; private set; }

    /// <summary>Opciones de modificadores elegidas; vacía hasta la US-02b.</summary>
    public IReadOnlyList<Guid> OpcionIds { get; private set; } = [];

    /// <summary>Posición de inserción en el carrito (base 0).</summary>
    public int Orden { get; private set; }

    /// <summary>Precio unitario que vio el cliente en el resumen final (025/RF-05); null si no hay resumen.</summary>
    public decimal? PrecioMostrado { get; private set; }

    internal void Sumar(int cantidad) => Cantidad += cantidad;

    internal void FijarPrecioMostrado(decimal? precio) => PrecioMostrado = precio;

    internal void FijarOrden(int orden) => Orden = orden;
}
