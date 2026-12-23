using Restaurante.Application.Features.Tablero.Acciones;
using Restaurante.Application.Features.Tablero.Cancelacion;
using Restaurante.Application.Features.WhatsApp.Avisos;

namespace Restaurante.Application.Tests.Features.WhatsApp;

/// <summary>Texto simulado de cada aviso tipado (031).</summary>
public sealed class AvisoWhatsAppTests
{
    [Fact(DisplayName = "031/RF-01: el texto simulado del código usa el formato de la plantilla de autenticación")]
    public void Texto_simulado_del_codigo()
    {
        Assert.Equal(
            "1234 es tu código de verificación. Este código caduca en 10 minutos.",
            new AvisoWhatsApp.CodigoPedido("1234").TextoSimulado());
    }

    [Fact(DisplayName = "031/RF-02: el texto simulado de la orden lista es el de MensajeLista")]
    public void Texto_simulado_de_la_orden_lista()
    {
        Assert.Equal(MensajeLista.Texto("Ana", 7), new AvisoWhatsApp.OrdenLista("Ana", 7).TextoSimulado());
    }

    [Fact(DisplayName = "031/RF-03: el texto simulado de la cancelación es el de TextosMotivoCancelacion")]
    public void Texto_simulado_de_la_cancelacion()
    {
        Assert.Equal(
            TextosMotivoCancelacion.Mensaje(7, "Se fue la luz"),
            new AvisoWhatsApp.PedidoCancelado(7, "Se fue la luz").TextoSimulado());
    }
}
