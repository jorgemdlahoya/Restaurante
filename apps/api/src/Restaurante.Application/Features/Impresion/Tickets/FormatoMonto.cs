using System.Globalization;

namespace Restaurante.Application.Features.Impresion.Tickets;

/// <summary>Formato de montos del ticket: cultura invariante fija, sin depender del servidor.</summary>
public static class FormatoMonto
{
    /// <summary>Tasa de IVA en por ciento; los precios ya lo incluyen.</summary>
    public const decimal TasaIva = 16m;

    /// <summary>Monto como <c>$1,234.50</c>.</summary>
    public static string Formatear(decimal monto) =>
        "$" + monto.ToString("#,##0.00", CultureInfo.InvariantCulture);

    /// <summary>IVA contenido en un total que ya lo incluye, redondeado a 2 decimales (mitad hacia arriba).</summary>
    public static decimal IvaIncluido(decimal total) =>
        Math.Round(total * TasaIva / (100m + TasaIva), 2, MidpointRounding.AwayFromZero);
}
