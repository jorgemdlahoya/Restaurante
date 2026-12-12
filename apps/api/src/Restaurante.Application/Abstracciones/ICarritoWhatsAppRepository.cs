using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Abstracciones;

/// <summary>Carritos de WhatsApp de la sucursal del contexto (024/RF-07, RF-16, RF-17).</summary>
public interface ICarritoWhatsAppRepository
{
    /// <summary>Carrito del teléfono en la sucursal del contexto, con sus líneas; aunque esté caducado.</summary>
    Task<CarritoWhatsApp?> ObtenerAsync(string telefono, CancellationToken ct);

    void Agregar(CarritoWhatsApp carrito);

    void Quitar(CarritoWhatsApp carrito);

    /// <summary>Sin contexto: borra, con sus líneas, los carritos con último cambio anterior a <paramref name="limite"/>.</summary>
    Task<int> BorrarCaducadosAsync(DateTimeOffset limite, CancellationToken ct);

    Task GuardarCambiosAsync(CancellationToken ct);
}
