namespace Restaurante.Application.Features.Pedidos.Verificacion;

/// <summary>Mensajes de error de la verificación del pedido web (016).</summary>
public static class MensajesVerificacion
{
    public const string DemasiadosCodigos = "Demasiados códigos para este número. Inténtalo más tarde";
    public const string CodigoSinFormato = "El código debe tener 4 dígitos";
    public const string CodigoAgotado = "Código incorrecto. Pide un código nuevo";
    public const string PedidoNoEncontrado = "Pedido no encontrado";
    public const string CodigoVencido = "Tu código venció. Pide uno nuevo";
    public const string PideCodigoNuevo = "Pide un código nuevo";
    public const string PedidoExpirado = "Tu pedido expiró. Vuelve a hacerlo";
    public const string NoSePuedeConfirmar = "Este pedido ya no se puede confirmar";
    public const string NoSePuedeCancelar = "Este pedido ya no se puede cancelar";
    public const string IntentaloDeNuevo = "Inténtalo de nuevo";

    public static string CodigoIncorrecto(int intentosRestantes) =>
        $"Código incorrecto. Te quedan {intentosRestantes} intentos";
}
