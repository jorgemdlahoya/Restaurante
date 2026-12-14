namespace Restaurante.Domain.WhatsApp;

/// <summary>Línea de un carrito de WhatsApp: una variante y su cantidad (024/RF-07).</summary>
public sealed class LineaCarritoWhatsApp
{
    // Requerido por EF Core.
    private LineaCarritoWhatsApp() { }

    internal LineaCarritoWhatsApp(
        Guid carritoId, Guid varianteId, IReadOnlyList<Guid> opcionIds, int cantidad, int orden)
    {
        OpcionIds = opcionIds;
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

    /// <summary>Opciones de modificadores elegidas en orden canónico (026/RF-15); vacía si no hay.</summary>
    public IReadOnlyList<Guid> OpcionIds { get; private set; } = [];

    /// <summary>Posición de inserción en el carrito (base 0).</summary>
    public int Orden { get; private set; }

    /// <summary>Precio unitario que vio el cliente en el resumen final (025/RF-05); null si no hay resumen.</summary>
    public decimal? PrecioMostrado { get; private set; }

    /// <summary>Compara las opciones como conjunto, sin importar el orden.</summary>
    internal bool TieneLasOpciones(IReadOnlyList<Guid> opcionIds) =>
        OpcionIds.Count == opcionIds.Count && OpcionIds.Order().SequenceEqual(opcionIds.Order());

    internal void Sumar(int cantidad) => Cantidad += cantidad;

    internal void FijarCantidad(int cantidad) => Cantidad = cantidad;

    internal void FijarPrecioMostrado(decimal? precio) => PrecioMostrado = precio;

    internal void FijarOrden(int orden) => Orden = orden;
}
