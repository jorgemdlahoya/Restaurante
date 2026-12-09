using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Privacidad;

namespace Restaurante.Application.Tests.Dobles;

/// <summary>Almacén común de pedidos y consentimientos: lo agregado se confirma al guardar y se revierte si la transacción falla.</summary>
public sealed class AlmacenPedidos
{
    public List<Pedido> Pedidos { get; } = new();

    public List<Consentimiento> Consentimientos { get; } = new();

    public Dictionary<(Guid Sucursal, DateOnly Fecha), int> Numeros { get; } = new();

    public List<Pedido> PedidosPendientes { get; } = new();

    public List<Consentimiento> ConsentimientosPendientes { get; } = new();

    public (List<Pedido>, List<Consentimiento>, Dictionary<(Guid, DateOnly), int>) Instantanea() =>
        ([.. Pedidos], [.. Consentimientos], new Dictionary<(Guid, DateOnly), int>(Numeros));

    public void Restaurar((List<Pedido> Pedidos, List<Consentimiento> Consentimientos, Dictionary<(Guid, DateOnly), int> Numeros) i)
    {
        Pedidos.Clear();
        Pedidos.AddRange(i.Pedidos);
        Consentimientos.Clear();
        Consentimientos.AddRange(i.Consentimientos);
        Numeros.Clear();
        foreach (var (clave, valor) in i.Numeros)
        {
            Numeros[clave] = valor;
        }

        PedidosPendientes.Clear();
        ConsentimientosPendientes.Clear();
    }
}

/// <summary>Doble en memoria de <see cref="IPedidoRepository"/> con la unicidad de la clave por sucursal.</summary>
public sealed class PedidoRepositoryEnMemoria(AlmacenPedidos almacen) : IPedidoRepository
{
    /// <summary>Si es verdadero, la primera búsqueda por clave responde «no existe» aunque exista (carrera).</summary>
    public bool OcultarPrimeraBusqueda { get; set; }

    /// <summary>Si es verdadero, el trabajo de la primera transacción se ejecuta, se revierte y se reejecuta.</summary>
    public bool ReejecutarTransaccion { get; set; }

    public Task<Pedido?> ObtenerPorClaveAsync(Guid sucursalId, Guid clave, CancellationToken ct)
    {
        if (OcultarPrimeraBusqueda)
        {
            OcultarPrimeraBusqueda = false;
            return Task.FromResult<Pedido?>(null);
        }

        return Task.FromResult(almacen.Pedidos.FirstOrDefault(p => p.SucursalId == sucursalId && p.ClaveIdempotencia == clave));
    }

    public Task<int> SiguienteNumeroAsync(Guid sucursalId, DateOnly fechaLocal, CancellationToken ct)
    {
        var clave = (sucursalId, fechaLocal);
        var siguiente = almacen.Numeros.GetValueOrDefault(clave) + 1;
        almacen.Numeros[clave] = siguiente;
        return Task.FromResult(siguiente);
    }

    public Task<Pedido?> ObtenerPorIdAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(almacen.Pedidos.FirstOrDefault(p => p.Id == id));

    public Task<int> ExpirarPendientesAsync(DateTimeOffset limite, CancellationToken ct)
    {
        var vencidos = almacen.Pedidos.Where(p =>
            p.Estado == EstadoPedido.PendienteConfirmacion && p.Canal == CanalPedido.Web && p.CreadoEn < limite).ToList();
        vencidos.ForEach(p => p.Expirar());
        return Task.FromResult(vencidos.Count);
    }

    public void Agregar(Pedido pedido) => almacen.PedidosPendientes.Add(pedido);

    public async Task<T> EnTransaccionAsync<T>(Func<CancellationToken, Task<T>> trabajo, CancellationToken ct)
    {
        var antes = almacen.Instantanea();
        try
        {
            if (ReejecutarTransaccion)
            {
                // Un fallo transitorio tras el primer intento: se revierte y se reejecuta el trabajo.
                ReejecutarTransaccion = false;
                await trabajo(ct);
                almacen.Restaurar(antes);
            }

            return await trabajo(ct);
        }
        catch
        {
            almacen.Restaurar(antes);
            throw;
        }
    }

    public Task GuardarCambiosAsync(CancellationToken ct)
    {
        if (almacen.PedidosPendientes.Any(nuevo => almacen.Pedidos.Any(
                p => p.SucursalId == nuevo.SucursalId && p.ClaveIdempotencia == nuevo.ClaveIdempotencia)))
        {
            almacen.PedidosPendientes.Clear();
            almacen.ConsentimientosPendientes.Clear();
            throw new PedidoDuplicadoException();
        }

        almacen.Pedidos.AddRange(almacen.PedidosPendientes);
        almacen.Consentimientos.AddRange(almacen.ConsentimientosPendientes);
        almacen.PedidosPendientes.Clear();
        almacen.ConsentimientosPendientes.Clear();
        return Task.CompletedTask;
    }
}

public sealed class ConsentimientoRepositoryEnMemoria(AlmacenPedidos almacen) : IConsentimientoRepository
{
    public void Agregar(Consentimiento consentimiento) => almacen.ConsentimientosPendientes.Add(consentimiento);
}

/// <summary>Proveedor de aviso de prueba; guarda los slugs que se le pidieron.</summary>
public sealed class ProveedorAvisoFalso(AvisoPrivacidad? aviso) : IProveedorAvisoPrivacidad
{
    public List<string> SlugsPedidos { get; } = new();

    public Task<AvisoPrivacidad?> ObtenerAsync(string slugRestaurante, CancellationToken ct)
    {
        SlugsPedidos.Add(slugRestaurante);
        return Task.FromResult(aviso);
    }
}
