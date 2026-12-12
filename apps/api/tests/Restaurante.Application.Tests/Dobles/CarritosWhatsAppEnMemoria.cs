using Restaurante.Application.Abstracciones;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Tests.Dobles;

/// <summary>Carritos de WhatsApp en memoria (uno por teléfono, como lo acota el filtro de sucursal).</summary>
public sealed class CarritosWhatsAppEnMemoria : ICarritoWhatsAppRepository
{
    public List<CarritoWhatsApp> Carritos { get; } = new();

    public int GuardadosLlamados { get; private set; }

    public Task<CarritoWhatsApp?> ObtenerAsync(string telefono, CancellationToken ct) =>
        Task.FromResult(Carritos.FirstOrDefault(c => c.Telefono == telefono));

    public void Agregar(CarritoWhatsApp carrito) => Carritos.Add(carrito);

    public void Quitar(CarritoWhatsApp carrito) => Carritos.Remove(carrito);

    public Task<int> BorrarCaducadosAsync(DateTimeOffset limite, CancellationToken ct) =>
        Task.FromResult(Carritos.RemoveAll(c => c.UltimoCambio < limite));

    public Task GuardarCambiosAsync(CancellationToken ct)
    {
        GuardadosLlamados++;
        return Task.CompletedTask;
    }
}
