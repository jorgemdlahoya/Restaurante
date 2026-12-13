using Restaurante.Application.Features.WhatsApp.Bot;

namespace Restaurante.Application.Tests.Features.WhatsApp;

public class ReglaGrupoWhatsAppTests
{
    [Fact(DisplayName = "026/RF-04: Texto(2,2) = \"Elige 2\"; Texto(0,3) = \"Hasta 3\"; Texto(1,2) = \"Elige 1 a 2\"")]
    public void Texto_de_la_regla_del_grupo()
    {
        Assert.Equal("Elige 2", ReglaGrupoWhatsApp.Texto(2, 2));
        Assert.Equal("Hasta 3", ReglaGrupoWhatsApp.Texto(0, 3));
        Assert.Equal("Elige 1 a 2", ReglaGrupoWhatsApp.Texto(1, 2));
    }
}
