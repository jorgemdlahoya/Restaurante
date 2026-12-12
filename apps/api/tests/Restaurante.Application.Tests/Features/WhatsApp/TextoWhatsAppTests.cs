using System.Globalization;
using Restaurante.Application.Features.WhatsApp.Mensajes;

namespace Restaurante.Application.Tests.Features.WhatsApp;

public class TextoWhatsAppTests
{
    [Fact(DisplayName = "023/RF-19: un título de 30 caracteres se recorta a 24 con …")]
    public void Titulo_largo_se_recorta_a_24()
    {
        var titulo = TextoWhatsApp.TituloFila(new string('a', 30), null);

        Assert.Equal(new string('a', 23) + "…", titulo);
        Assert.Equal(24, titulo.Length);
    }

    [Fact(DisplayName = "023/RF-19: un emoji o una letra con acento descompuesto en el corte no se parte")]
    public void Corte_no_parte_grafemas()
    {
        // Emoji (par sustituto) que cruzaría el límite: se corta antes.
        var conEmoji = TextoWhatsApp.TituloFila(new string('a', 22) + "😀" + "bbb", null);
        Assert.Equal(new string('a', 22) + "…", conEmoji);

        // Emoji que cabe justo.
        var cabe = TextoWhatsApp.TituloFila(new string('a', 21) + "😀" + "bbbbb", null);
        Assert.Equal(new string('a', 21) + "😀…", cabe);
        Assert.Equal(24, cabe.Length);

        // e + acento combinante en el corte: no queda una e suelta ni un acento huérfano.
        var descompuesto = TextoWhatsApp.TituloFila(new string('a', 22) + "é" + "xxxxx", null);
        Assert.Equal(new string('a', 22) + "…", descompuesto);
        Assert.True(descompuesto.IsNormalized(System.Text.NormalizationForm.FormD));
        Assert.DoesNotContain('́', descompuesto);

        // Con la letra descompuesta dentro del límite se conserva completa.
        var dentro = TextoWhatsApp.TituloFila(new string('a', 21) + "é" + "xxxxx", null);
        Assert.Equal(new string('a', 21) + "é…", dentro);
        Assert.All(new[] { conEmoji, cabe, descompuesto, dentro }, t => Assert.True(t.Length <= 24));
        Assert.Equal(1, new StringInfo("é").LengthInTextElements);
    }

    [Fact(DisplayName = "023/RF-19: un nombre corto se usa tal cual")]
    public void Nombre_corto_se_usa_tal_cual()
    {
        Assert.Equal("Pozoles", TextoWhatsApp.TituloFila(new string('x', 40), "Pozoles"));
        Assert.Equal("Tacos", TextoWhatsApp.TituloFila("Tacos", null));
        Assert.Equal(new string('x', 24), TextoWhatsApp.TituloFila(new string('x', 24), "  "));
    }

    [Fact(DisplayName = "023/RF-19: Recortar deja intacto un texto dentro del límite y siempre cabe en él")]
    public void Recortar_respeta_limite()
    {
        Assert.Equal("hola", TextoWhatsApp.Recortar("hola", 4));
        Assert.Equal("hol…", TextoWhatsApp.Recortar("hola mundo", 4));
        Assert.Equal("", TextoWhatsApp.Recortar("", 20));
        Assert.True(TextoWhatsApp.Recortar(string.Concat(Enumerable.Repeat("😀", 50)), 20).Length <= 20);
    }

    [Fact(DisplayName = "023/RF-15: la descripción es \"$85.00 · Pozole rojo\" con precio y descripción")]
    public void Descripcion_con_precio_y_texto()
    {
        Assert.Equal("$85.00 · Pozole rojo", TextoWhatsApp.DescripcionPlatillo(85m, false, "Pozole rojo"));
    }

    [Fact(DisplayName = "023/RF-15: con variantes la descripción empieza con \"Desde $85.00 · \"")]
    public void Descripcion_con_variantes()
    {
        Assert.Equal("Desde $1,234.50 · Pozole", TextoWhatsApp.DescripcionPlatillo(1234.5m, true, "Pozole"));
    }

    [Fact(DisplayName = "023/RF-15: sin descripción sólo va el precio")]
    public void Descripcion_sin_texto()
    {
        Assert.Equal("$85.00", TextoWhatsApp.DescripcionPlatillo(85m, false, null));
        Assert.Equal("Desde $85.00", TextoWhatsApp.DescripcionPlatillo(85m, true, "  "));
    }

    [Fact(DisplayName = "023/RF-15: la descripción se recorta a 72 con …")]
    public void Descripcion_se_recorta_a_72()
    {
        var resultado = TextoWhatsApp.DescripcionPlatillo(85m, false, new string('d', 200));

        Assert.Equal(72, resultado.Length);
        Assert.StartsWith("$85.00 · ddd", resultado);
        Assert.EndsWith("…", resultado);
    }
}
