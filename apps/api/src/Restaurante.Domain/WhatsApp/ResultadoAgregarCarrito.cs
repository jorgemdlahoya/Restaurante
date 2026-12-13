namespace Restaurante.Domain.WhatsApp;

/// <summary>Resultado de agregar una variante al carrito de WhatsApp (024/RF-07, RF-08, RF-09, RNF-03).</summary>
public abstract record ResultadoAgregarCarrito
{
    private ResultadoAgregarCarrito() { }

    /// <summary>Se creó una línea nueva.</summary>
    public sealed record Agregada : ResultadoAgregarCarrito;

    /// <summary>Se sumó a una línea existente; <paramref name="Total"/> es la cantidad resultante de la línea.</summary>
    public sealed record Sumada(int Total) : ResultadoAgregarCarrito;

    /// <summary>La suma pasaría de 99; <paramref name="Actual"/> es la cantidad que ya tiene la línea.</summary>
    public sealed record ExcedeMaximoPorLinea(int Actual) : ResultadoAgregarCarrito;

    /// <summary>El carrito ya tiene 20 líneas y la variante no está entre ellas.</summary>
    public sealed record ExcedeMaximoLineas : ResultadoAgregarCarrito;

    /// <summary>El mismo mensaje ya se aplicó (reintento); no hay cambios.</summary>
    public sealed record YaAplicado : ResultadoAgregarCarrito;
}
