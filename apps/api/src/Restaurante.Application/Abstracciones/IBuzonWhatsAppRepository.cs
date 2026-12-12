using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Abstracciones;

/// <summary>Buzón simulado de mensajes salientes (023/RF-24, RF-26).</summary>
public interface IBuzonWhatsAppRepository
{
    void Agregar(MensajeBuzonWhatsApp mensaje);

    Task GuardarCambiosAsync(CancellationToken ct);

    /// <summary>Sin filtros, por <c>CreadoEn</c> ascendente.</summary>
    Task<IReadOnlyList<MensajeBuzonWhatsApp>> ListarPorTelefonoAsync(string telefono, CancellationToken ct);

    /// <summary>Borra los anteriores al límite (sin filtros) y devuelve cuántos.</summary>
    Task<int> PurgarAnterioresAsync(DateTimeOffset limite, CancellationToken ct);
}
