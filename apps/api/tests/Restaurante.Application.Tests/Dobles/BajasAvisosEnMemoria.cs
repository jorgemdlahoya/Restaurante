using Restaurante.Application.Abstracciones;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Tests.Dobles;

/// <summary>Bajas de avisos en memoria; alta idempotente por (sucursal, teléfono).</summary>
public sealed class BajasAvisosEnMemoria : IBajaAvisosRepository
{
    public List<BajaAvisosWhatsApp> Bajas { get; } = new();

    public Task<bool> EstaDadoDeBajaAsync(Guid sucursalId, string telefono, CancellationToken ct) =>
        Task.FromResult(Bajas.Any(b => b.SucursalId == sucursalId && b.Telefono == telefono));

    public Task DarDeBajaAsync(Guid restauranteId, Guid sucursalId, string telefono, DateTimeOffset ahora, CancellationToken ct)
    {
        if (!Bajas.Any(b => b.SucursalId == sucursalId && b.Telefono == telefono))
        {
            Bajas.Add(BajaAvisosWhatsApp.Crear(restauranteId, sucursalId, telefono, ahora));
        }

        return Task.CompletedTask;
    }

    public Task QuitarAsync(Guid sucursalId, string telefono, CancellationToken ct)
    {
        Bajas.RemoveAll(b => b.SucursalId == sucursalId && b.Telefono == telefono);
        return Task.CompletedTask;
    }
}
