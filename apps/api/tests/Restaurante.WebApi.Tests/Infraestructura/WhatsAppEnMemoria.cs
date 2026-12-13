using Restaurante.Application.Abstracciones;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.WebApi.Tests.Infraestructura;

/// <summary>
/// Bandeja, conversaciones y buzón de WhatsApp (023) compartidos por todas las peticiones de una <see cref="FabricaApi"/>.
/// <see cref="TelefonosQueFallan"/> hace que guardar en el buzón lance una excepción (con el teléfono y un texto en el
/// mensaje, para comprobar que el registro no los repite).
/// </summary>
public sealed class AlmacenWhatsApp
{
    public List<MensajeEntranteWhatsApp> Bandeja { get; } = [];

    public List<ConversacionWhatsApp> Conversaciones { get; } = [];

    public List<MensajeBuzonWhatsApp> Buzon { get; } = [];

    public List<CarritoWhatsApp> Carritos { get; } = [];

    public HashSet<string> TelefonosQueFallan { get; } = [];

    /// <summary>Si es <c>true</c>, guardar en la bandeja lanza (simula la base caída al recibir el webhook).</summary>
    public bool FallarAlGuardarBandeja { get; set; }

    /// <summary>Ids de mensajes que <c>ObtenerAsync</c> no encuentra (simula un contexto que no los abarca).</summary>
    public HashSet<Guid> FueraDeAmbito { get; } = [];

    /// <summary>Veces que se invocó la purga del buzón.</summary>
    public int Purgas { get; set; }
}

/// <summary>
/// Bandeja en memoria: <see cref="ListarPendientesAsync"/> y <see cref="RegistrarFalloAsync"/> sin filtros, como el
/// repositorio real; <see cref="ObtenerAsync"/> con los del contexto.
/// </summary>
public sealed class BandejaWhatsAppRepositoryEnMemoria(
    AlmacenWhatsApp almacen, IContextoRestaurante contexto, IContextoSucursal contextoSucursal) : IBandejaWhatsAppRepository
{
    public Task<bool> ExisteAsync(string idWhatsApp, CancellationToken ct) =>
        Task.FromResult(almacen.Bandeja.Any(m => m.IdWhatsApp == idWhatsApp));

    public void Agregar(MensajeEntranteWhatsApp mensaje) => almacen.Bandeja.Add(mensaje);

    public Task<bool> GuardarCambiosAsync(CancellationToken ct) =>
        almacen.FallarAlGuardarBandeja
            ? throw new InvalidOperationException("Falla simulada al guardar la bandeja")
            : Task.FromResult(true);

    public Task<IReadOnlyList<MensajeEntranteWhatsApp>> ListarPendientesAsync(int maximo, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<MensajeEntranteWhatsApp>>(almacen.Bandeja
            .Where(m => m.Estado == EstadoMensajeEntrante.Pendiente)
            .OrderBy(m => m.SucursalId).ThenBy(m => m.Telefono).ThenBy(m => m.FechaEnvio).ThenBy(m => m.RecibidoEn)
            .Take(maximo)
            .ToList());

    public Task<MensajeEntranteWhatsApp?> ObtenerAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(almacen.Bandeja.FirstOrDefault(m =>
            m.Id == id && !almacen.FueraDeAmbito.Contains(id) && m.RestauranteId == contexto.RestauranteId && m.SucursalId == contextoSucursal.SucursalId));

    public Task RegistrarFalloAsync(Guid id, DateTimeOffset ahora, CancellationToken ct)
    {
        var mensaje = almacen.Bandeja.FirstOrDefault(m => m.Id == id);
        if (mensaje is { Estado: EstadoMensajeEntrante.Pendiente })
        {
            mensaje.RegistrarFallo(ahora);
        }

        return Task.CompletedTask;
    }
}

public sealed class ConversacionWhatsAppRepositoryEnMemoria(
    AlmacenWhatsApp almacen, IContextoRestaurante contexto, IContextoSucursal contextoSucursal)
    : IConversacionWhatsAppRepository
{
    public Task<ConversacionWhatsApp?> ObtenerAsync(string telefono, CancellationToken ct) =>
        Task.FromResult(almacen.Conversaciones.FirstOrDefault(c =>
            c.Telefono == telefono && c.RestauranteId == contexto.RestauranteId && c.SucursalId == contextoSucursal.SucursalId));

    public void Agregar(ConversacionWhatsApp conversacion) => almacen.Conversaciones.Add(conversacion);

    public Task GuardarCambiosAsync(CancellationToken ct) => Task.CompletedTask;
}

/// <summary>Carritos en memoria acotados a restaurante y sucursal del contexto; la purga no usa contexto.</summary>
public sealed class CarritoWhatsAppRepositoryEnMemoria(
    AlmacenWhatsApp almacen, IContextoRestaurante contexto, IContextoSucursal contextoSucursal)
    : ICarritoWhatsAppRepository
{
    public Task<CarritoWhatsApp?> ObtenerAsync(string telefono, CancellationToken ct) =>
        Task.FromResult(almacen.Carritos.FirstOrDefault(c =>
            c.Telefono == telefono && c.RestauranteId == contexto.RestauranteId && c.SucursalId == contextoSucursal.SucursalId));

    public void Agregar(CarritoWhatsApp carrito) => almacen.Carritos.Add(carrito);

    public void Quitar(CarritoWhatsApp carrito) => almacen.Carritos.Remove(carrito);

    public Task<int> BorrarCaducadosAsync(DateTimeOffset limite, CancellationToken ct) =>
        Task.FromResult(almacen.Carritos.RemoveAll(c => c.UltimoCambio < limite));

    public Task GuardarCambiosAsync(CancellationToken ct) => Task.CompletedTask;
}

public sealed class BuzonWhatsAppRepositoryEnMemoria(AlmacenWhatsApp almacen) : IBuzonWhatsAppRepository
{
    public void Agregar(MensajeBuzonWhatsApp mensaje)
    {
        if (almacen.TelefonosQueFallan.Contains(mensaje.Telefono))
        {
            throw new InvalidOperationException($"Falla simulada con {mensaje.Telefono} y {mensaje.Contenido}");
        }

        almacen.Buzon.Add(mensaje);
    }

    public Task GuardarCambiosAsync(CancellationToken ct) => Task.CompletedTask;

    public Task<IReadOnlyList<MensajeBuzonWhatsApp>> ListarPorTelefonoAsync(string telefono, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<MensajeBuzonWhatsApp>>(
            almacen.Buzon.Where(m => m.Telefono == telefono).OrderBy(m => m.CreadoEn).ToList());

    public Task<int> PurgarAnterioresAsync(DateTimeOffset limite, CancellationToken ct)
    {
        almacen.Purgas++;
        return Task.FromResult(almacen.Buzon.RemoveAll(m => m.CreadoEn < limite));
    }
}
