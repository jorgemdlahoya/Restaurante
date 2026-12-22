using Restaurante.Domain.Impresion;

namespace Restaurante.Application.Features.Tablero.Reimpresion;

/// <summary>Textos que ve el usuario cuando no se puede reimprimir (030/RF-03, RF-05, RF-06, RF-07).</summary>
public static class MensajesReimpresion
{
    public const string NoReimprimible = "Este pedido ya no se puede reimprimir";

    public static string Esperando(EstacionImpresion estacion) =>
        $"Ya hay un ticket de {estacion} esperando impresión";

    public static string Fallido(EstacionImpresion estacion) =>
        $"El ticket de {estacion} falló: reintenta desde el teléfono de impresión";

    public static string SinImpresora(EstacionImpresion estacion) =>
        $"No hay una impresora activa para {estacion} en esta sucursal";
}
