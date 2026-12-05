using Restaurante.Domain.Privacidad;

namespace Restaurante.Application.Abstracciones;

/// <summary>Entrega el aviso de privacidad vigente de un restaurante (014/RF-01).</summary>
public interface IProveedorAvisoPrivacidad
{
    /// <summary>Aviso válido del restaurante, o <c>null</c> si no hay ninguno publicable.</summary>
    Task<AvisoPrivacidad?> ObtenerAsync(string slugRestaurante, CancellationToken ct);
}
