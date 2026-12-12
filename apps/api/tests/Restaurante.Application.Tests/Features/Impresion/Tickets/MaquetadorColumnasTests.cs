using Restaurante.Application.Features.Impresion.Tickets;

namespace Restaurante.Application.Tests.Features.Impresion.Tickets;

/// <summary>Salto de línea por palabras y renglón con precio a la derecha (022/RF-02, RF-07, RF-09).</summary>
public class MaquetadorColumnasTests
{
    [Fact(DisplayName = "022/RF-07: un nombre de 60 caracteres se envuelve en renglones de como máximo 23 columnas con sangría de 2")]
    public void Envuelve_con_sangria()
    {
        var texto = "Agua de horchata con canela de la casa y un toque de vainilla";
        texto = texto[..60].TrimEnd();

        var renglones = MaquetadorColumnas.Envolver(texto, 23);

        Assert.True(renglones.Count > 1);
        Assert.All(renglones, r => Assert.True(r.Length <= 23, r));
        Assert.False(renglones[0].StartsWith(' '));
        Assert.All(renglones.Skip(1), r => Assert.StartsWith("  ", r));
        Assert.Equal(texto, string.Join(' ', renglones.Select(r => r.Trim())));
    }

    [Fact(DisplayName = "022/RF-07: una palabra de 40 letras se corta para no exceder el ancho")]
    public void Corta_palabra_larga()
    {
        var palabra = new string('x', 40);

        var renglones = MaquetadorColumnas.Envolver("a " + palabra, 20);

        Assert.All(renglones, r => Assert.True(r.Length <= 20, r));
        Assert.Equal(palabra, string.Concat(renglones.Skip(1).Select(r => r.Trim())));
        Assert.Equal("a", renglones[0]);
    }

    [Theory(DisplayName = "022/RF-07: una palabra larga con un emoji no se parte por la mitad del emoji")]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void No_parte_pares_sustitutos(int columnas)
    {
        var palabra = "abc😀def😀ghi😀jkl😀mno";

        var renglones = MaquetadorColumnas.Envolver(palabra, columnas);

        foreach (var r in renglones)
        {
            for (var i = 0; i < r.Length; i++)
            {
                if (char.IsHighSurrogate(r[i]))
                {
                    Assert.True(i + 1 < r.Length && char.IsLowSurrogate(r[i + 1]), r);
                    i++;
                }
                else
                {
                    Assert.False(char.IsLowSurrogate(r[i]), r);
                }
            }
        }

        Assert.Equal(palabra, string.Concat(renglones.Select(r => r.Trim())));
    }

    [Fact(DisplayName = "022/RF-02: ConPrecio rechaza un precio más ancho que su columna")]
    public void Con_precio_ancho_insuficiente()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MaquetadorColumnas.ConPrecio("Tacos", "$12,345.00", 32, 8));
    }

    [Fact(DisplayName = "022/RF-09: ConPrecio(\"2 Tacos al pastor\", \"$90.00\", 32, 8) da \"2 Tacos al pastor         $90.00\"")]
    public void Con_precio()
    {
        var renglones = MaquetadorColumnas.ConPrecio("2 Tacos al pastor", "$90.00", 32, 8);

        Assert.Equal(["2 Tacos al pastor         $90.00"], renglones);
    }

    [Fact(DisplayName = "022/RF-09: ConPrecio pone el precio sólo en el primer renglón y las continuaciones van sin espacios finales")]
    public void Con_precio_texto_largo()
    {
        var renglones = MaquetadorColumnas.ConPrecio("1 Agua de horchata con canela de la casa", "$25.00", 32, 8);

        Assert.Equal(["1 Agua de horchata con    $25.00", "  canela de la casa"], renglones);
    }

    [Theory(DisplayName = "022/RF-02: ningún renglón devuelto excede las columnas pedidas")]
    [InlineData(32)]
    [InlineData(48)]
    public void Ningun_renglon_excede(int columnas)
    {
        var texto = "2 Hamburguesa especial con " + new string('z', 70) + " y papas fritas a la francesa con queso";

        Assert.All(MaquetadorColumnas.Envolver(texto, columnas), r => Assert.True(r.Length <= columnas, r));
        Assert.All(MaquetadorColumnas.ConPrecio(texto, "$1,234.50", columnas, 9), r => Assert.True(r.Length <= columnas, r));
    }
}
