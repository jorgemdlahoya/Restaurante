using Restaurante.Domain.Pedidos;

namespace Restaurante.Domain.Tests.Pedidos;

public class NombreClienteTests
{
    private const string Corto = "El nombre debe tener al menos 3 caracteres";
    private const string Largo = "El nombre no puede superar 80 caracteres";
    private const string Caracteres = "El nombre sólo puede tener letras, espacios, apóstrofo y guion";

    public static TheoryData<string?, string[]> Casos => new()
    {
        { "José Ñúñez", Array.Empty<string>() },
        { "O'Neil-Pérez", Array.Empty<string>() },
        { "Ana María", Array.Empty<string>() },
        { "D’Artagnan", Array.Empty<string>() },
        { new string('a', 80), Array.Empty<string>() },
        { "Al", new[] { Corto } },
        { "  Al  ", new[] { Corto } },
        { "", new[] { Corto } },
        { null, new[] { Corto } },
        { "Juan123", new[] { Caracteres } },
        { "Ana!", new[] { Caracteres } },
        { "-Ana", new[] { Caracteres } },
        { new string('a', 81), new[] { Largo } },
    };

    [Theory(DisplayName = "015/RF-02: valida el nombre del cliente")]
    [MemberData(nameof(Casos))]
    public void Errores_ReportaMensajes(string? nombre, string[] esperados)
    {
        Assert.Equal(esperados, NombreCliente.Errores(nombre));
    }

    [Fact(DisplayName = "015/RF-02: Normalizar recorta el nombre")]
    public void Normalizar_Recorta()
    {
        Assert.Equal("Ana María", NombreCliente.Normalizar("  Ana María "));
    }

    [Fact(DisplayName = "015/RF-02: un nombre con marcas combinantes (NFD) es válido y se normaliza a FormC")]
    public void Nfd_Se_Acepta_Y_Se_Compone()
    {
        var nfd = "José Ñúñez";

        Assert.Empty(NombreCliente.Errores(nfd));
        Assert.Equal("José Ñúñez", NombreCliente.Normalizar(nfd));
    }
}
