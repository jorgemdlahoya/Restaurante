using Restaurante.Application.Abstracciones;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Tests.Dobles;

/// <summary>Bandeja en memoria que emula el índice único de <c>id_whatsapp</c> al guardar.</summary>
public sealed class BandejaWhatsAppEnMemoria : IBandejaWhatsAppRepository
{
    private readonly List<MensajeEntranteWhatsApp> _agregados = new();

    public List<MensajeEntranteWhatsApp> Mensajes { get; } = new();

    public Task<bool> ExisteAsync(string idWhatsApp, CancellationToken ct) =>
        Task.FromResult(Mensajes.Any(m => m.IdWhatsApp == idWhatsApp));

    public void Agregar(MensajeEntranteWhatsApp mensaje) => _agregados.Add(mensaje);

    public Task<bool> GuardarCambiosAsync(CancellationToken ct)
    {
        var duplicado = _agregados.Any(a => Mensajes.Any(m => m.IdWhatsApp == a.IdWhatsApp));
        if (!duplicado)
        {
            Mensajes.AddRange(_agregados);
        }

        _agregados.Clear();
        return Task.FromResult(!duplicado);
    }

    public Task<IReadOnlyList<MensajeEntranteWhatsApp>> ListarPendientesAsync(int maximo, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<MensajeEntranteWhatsApp>>(Mensajes
            .Where(m => m.Estado == EstadoMensajeEntrante.Pendiente)
            .OrderBy(m => m.SucursalId).ThenBy(m => m.Telefono).ThenBy(m => m.FechaEnvio).ThenBy(m => m.RecibidoEn)
            .Take(maximo).ToList());

    public Task<MensajeEntranteWhatsApp?> ObtenerAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(Mensajes.FirstOrDefault(m => m.Id == id));

    public Task RegistrarFalloAsync(Guid id, DateTimeOffset ahora, CancellationToken ct)
    {
        var mensaje = Mensajes.FirstOrDefault(m => m.Id == id);
        if (mensaje is { Estado: EstadoMensajeEntrante.Pendiente })
        {
            mensaje.RegistrarFallo(ahora);
        }

        return Task.CompletedTask;
    }
}
