using Restaurante.Application.Features.Sucursales.EstadoAtencion;

namespace Restaurante.Application.Features.Directorio;

/// <summary>Texto de estado que muestra el directorio público de sucursales (008/RF-02).</summary>
public static class TextoEstadoDirectorio
{
    public const string Abierto = "Abierto";

    public const string SinApertura = "Cerrado por el momento";

    public static string De(EstadoAtencionDetalle detalle)
    {
        if (detalle.Abierta)
        {
            return Abierto;
        }

        return detalle.DiaApertura is null || detalle.HoraApertura is null
            ? SinApertura
            : $"Cerrado · abre {detalle.DiaApertura} a las {detalle.HoraApertura}";
    }
}
