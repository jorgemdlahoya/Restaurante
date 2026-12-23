using Restaurante.Application.Features.Tablero.Acciones;
using Restaurante.Application.Features.Tablero.Cancelacion;

namespace Restaurante.Application.Features.WhatsApp.Avisos;

/// <summary>
/// Aviso al cliente con sus datos, para que quien envía decida cómo presentarlo (plantilla de Meta o texto simulado)
/// (031/RF-01 a RF-03). Contiene datos sensibles: no se registra en el log (Art. 1.5).
/// </summary>
public abstract record AvisoWhatsApp
{
    private AvisoWhatsApp()
    {
    }

    /// <summary>Texto del aviso cuando el envío es simulado.</summary>
    public abstract string TextoSimulado();

    /// <summary>Código de confirmación del pedido web (031/RF-01).</summary>
    public sealed record CodigoPedido(string Codigo) : AvisoWhatsApp
    {
        public override string TextoSimulado() =>
            $"{Codigo} es tu código de verificación. Este código caduca en 10 minutos.";
    }

    /// <summary>La orden está lista para recoger (031/RF-02).</summary>
    public sealed record OrdenLista(string NombreCliente, int Numero) : AvisoWhatsApp
    {
        public override string TextoSimulado() => MensajeLista.Texto(NombreCliente, Numero);
    }

    /// <summary>Caja canceló el pedido (031/RF-03).</summary>
    public sealed record PedidoCancelado(int Numero, string Motivo) : AvisoWhatsApp
    {
        public override string TextoSimulado() => TextosMotivoCancelacion.Mensaje(Numero, Motivo);
    }
}
