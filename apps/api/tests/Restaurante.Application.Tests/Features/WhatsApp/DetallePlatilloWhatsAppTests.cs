using Restaurante.Application.Features.WhatsApp.Bot;

namespace Restaurante.Application.Tests.Features.WhatsApp;

public class DetallePlatilloWhatsAppTests
{
    private static PlatilloWhatsApp Platillo(
        string? descripcion, string[] ingredientes, params (string Nombre, decimal Precio)[] variantes) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Tacos", null, descripcion, ingredientes,
            variantes.Select(v => new VarianteWhatsApp(Guid.NewGuid(), v.Nombre, v.Precio, true)).ToList());

    [Fact(DisplayName = "023/RF-17: el detalle lleva *nombre*, descripción, \"Incluye: …\" y el precio")]
    public void PrecioUnico()
    {
        var texto = DetallePlatilloWhatsApp.Texto(
            Platillo("Con cebolla", ["tortilla", "carne"], ("Normal", 85m)));
        Assert.Equal("*Tacos*\nCon cebolla\nIncluye: tortilla, carne\n$85.00", texto);
    }

    [Fact(DisplayName = "023/RF-17: con variantes el detalle lleva una línea por variante")]
    public void Variantes()
    {
        var texto = DetallePlatilloWhatsApp.Texto(Platillo(null, ["a"], ("Chico", 95m), ("Grande", 1234.5m)));
        Assert.Equal("*Tacos*\nIncluye: a\nChico: $95.00\nGrande: $1,234.50", texto);
    }

    [Fact(DisplayName = "023/RF-17: sin ingredientes ni descripción omite esas líneas")]
    public void SinOpcionales() =>
        Assert.Equal("*Tacos*\n$85.00", DetallePlatilloWhatsApp.Texto(Platillo(" ", [], ("Normal", 85m))));
}
