using Restaurante.Application.Features.Impresion.Tickets;

namespace Restaurante.Application.Features.WhatsApp.Bot;

/// <summary>Texto del detalle de un platillo: nombre, descripción, ingredientes y precio(s).</summary>
public static class DetallePlatilloWhatsApp
{
    public static string Texto(PlatilloWhatsApp p)
    {
        var lineas = new List<string> { $"*{p.Nombre}*" };
        if (!string.IsNullOrWhiteSpace(p.Descripcion))
        {
            lineas.Add(p.Descripcion.Trim());
        }

        if (p.Ingredientes.Count > 0)
        {
            lineas.Add($"Incluye: {string.Join(", ", p.Ingredientes)}");
        }

        if (p.Variantes.Count == 1)
        {
            lineas.Add(FormatoMonto.Formatear(p.Variantes[0].Precio));
        }
        else
        {
            lineas.AddRange(p.Variantes.Select(v => $"{v.Nombre}: {FormatoMonto.Formatear(v.Precio)}"));
        }

        return string.Join("\n", lineas);
    }
}
