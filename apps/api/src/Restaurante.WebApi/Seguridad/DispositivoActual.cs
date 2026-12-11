using System.Globalization;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Impresion;

namespace Restaurante.WebApi.Seguridad;

/// <summary>
/// Impresora autenticada de la petición actual (scoped), leída de los claims que emite
/// <see cref="AutenticacionDispositivo"/>. Fuera de los endpoints del teléfono no hay dispositivo: leerlo es un error de
/// programación.
/// </summary>
public sealed class DispositivoActual(IHttpContextAccessor accesor) : IDispositivoActual
{
    public Guid Id => Guid.Parse(Claim(AutenticacionDispositivo.ClaimDispositivo), CultureInfo.InvariantCulture);

    public EstacionImpresion Estaciones =>
        (EstacionImpresion)int.Parse(Claim(AutenticacionDispositivo.ClaimEstaciones), CultureInfo.InvariantCulture);

    public AnchoPapel Ancho =>
        (AnchoPapel)int.Parse(Claim(AutenticacionDispositivo.ClaimAncho), CultureInfo.InvariantCulture);

    private string Claim(string tipo) =>
        accesor.HttpContext?.User.FindFirst(tipo)?.Value
        ?? throw new InvalidOperationException("No hay un dispositivo autenticado en la petición actual.");
}
