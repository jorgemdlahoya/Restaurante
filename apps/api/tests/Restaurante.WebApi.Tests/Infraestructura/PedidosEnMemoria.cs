using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.WhatsApp.Avisos;
using Restaurante.Domain.Pedidos;

namespace Restaurante.WebApi.Tests.Infraestructura;

/// <summary>
/// Almacén común de pedidos, consentimientos, verificaciones y envíos de código: emula el contexto compartido de EF,
/// así que lo agregado se confirma al guardar con cualquiera de los repositorios y se revierte si la transacción falla.
/// </summary>
public sealed class AlmacenPedidos
{
    public List<Pedido> Pedidos { get; } = new();

    public List<Consentimiento> Consentimientos { get; } = new();

    public List<VerificacionPedido> Verificaciones { get; } = new();

    public List<EnvioCodigo> Envios { get; } = new();

    public Dictionary<(Guid Sucursal, DateOnly Fecha), int> Numeros { get; } = new();

    public List<Pedido> PedidosPendientes { get; } = new();

    public List<Consentimiento> ConsentimientosPendientes { get; } = new();

    public List<VerificacionPedido> VerificacionesPendientes { get; } = new();

    public List<EnvioCodigo> EnviosPendientes { get; } = new();

    public Instantanea Capturar() =>
        new([.. Pedidos], [.. Consentimientos], [.. Verificaciones], [.. Envios], new Dictionary<(Guid, DateOnly), int>(Numeros));

    public void Restaurar(Instantanea i)
    {
        Reemplazar(Pedidos, i.Pedidos);
        Reemplazar(Consentimientos, i.Consentimientos);
        Reemplazar(Verificaciones, i.Verificaciones);
        Reemplazar(Envios, i.Envios);
        Numeros.Clear();
        foreach (var (clave, valor) in i.Numeros)
        {
            Numeros[clave] = valor;
        }

        DescartarPendientes();
    }

    /// <summary>Confirma todo lo pendiente, como un <c>SaveChanges</c> del contexto compartido.</summary>
    public void Confirmar()
    {
        Pedidos.AddRange(PedidosPendientes);
        Consentimientos.AddRange(ConsentimientosPendientes);
        Verificaciones.AddRange(VerificacionesPendientes);
        Envios.AddRange(EnviosPendientes);
        DescartarPendientes();
    }

    public void DescartarPendientes()
    {
        PedidosPendientes.Clear();
        ConsentimientosPendientes.Clear();
        VerificacionesPendientes.Clear();
        EnviosPendientes.Clear();
    }

    private static void Reemplazar<T>(List<T> destino, List<T> origen)
    {
        destino.Clear();
        destino.AddRange(origen);
    }

    public sealed record Instantanea(
        List<Pedido> Pedidos,
        List<Consentimiento> Consentimientos,
        List<VerificacionPedido> Verificaciones,
        List<EnvioCodigo> Envios,
        Dictionary<(Guid, DateOnly), int> Numeros);
}

/// <summary>
/// Doble en memoria de <see cref="IPedidoRepository"/> con la unicidad de la clave por sucursal. La búsqueda por id
/// emula los filtros globales: sólo ve pedidos del restaurante y la sucursal del contexto (016/RF-14). El contexto se
/// lee en cada consulta porque los middlewares lo fijan después de crear el ámbito.
/// </summary>
public sealed class PedidoRepositoryEnMemoria(
    AlmacenPedidos almacen, IContextoRestaurante restaurante, IContextoSucursal sucursal) : IPedidoRepository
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
        Task.FromResult(almacen.Pedidos.FirstOrDefault(p =>
            p.Id == id && p.RestauranteId == restaurante.RestauranteId && p.SucursalId == sucursal.SucursalId));

    public Task<int> ExpirarPendientesAsync(DateTimeOffset limite, CancellationToken ct)
    {
        var vencidos = almacen.Pedidos.Where(p =>
            p.Estado == EstadoPedido.PendienteConfirmacion && p.Canal == CanalPedido.Web && p.CreadoEn < limite).ToList();
        vencidos.ForEach(p => p.Expirar());
        return Task.FromResult(vencidos.Count);
    }

    private static readonly EstadoPedido[] EstadosConNombreRecordable =
        [EstadoPedido.Confirmada, EstadoPedido.EnPreparacion, EstadoPedido.ListaParaEntrega, EstadoPedido.Entregada];

    public Task<string?> ObtenerUltimoNombreAsync(Guid restauranteId, string telefono, CancellationToken ct) =>
        // Como el repositorio real: ignora la sucursal del contexto y acota el restaurante a mano.
        Task.FromResult(almacen.Pedidos
            .Where(p => p.RestauranteId == restauranteId && p.TelefonoCliente == telefono
                && EstadosConNombreRecordable.Contains(p.Estado))
            .OrderByDescending(p => p.CreadoEn)
            .Select(p => (string?)p.NombreCliente)
            .FirstOrDefault());

    public Task<int> ContarDeCanalDesdeAsync(string telefono, CanalPedido canal, DateTimeOffset desde, CancellationToken ct) =>
        Task.FromResult(almacen.Pedidos.Count(p =>
            p.RestauranteId == restaurante.RestauranteId && p.SucursalId == sucursal.SucursalId
            && p.TelefonoCliente == telefono && p.Canal == canal && p.CreadoEn > desde));

    /// <summary>Zona que devuelve <see cref="ObtenerZonaHorariaSucursalAsync"/>.</summary>
    public string ZonaHoraria { get; set; } = "America/Mexico_City";

    public Task<IReadOnlyList<Pedido>> ListarActivosAsync(IReadOnlyCollection<EstadoPedido> estados, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Pedido>>(
            [.. almacen.Pedidos
                .Where(p => p.RestauranteId == restaurante.RestauranteId && p.SucursalId == sucursal.SucursalId
                    && estados.Contains(p.Estado))
                .OrderBy(p => p.CreadoEn)]);

    public Task<string> ObtenerZonaHorariaSucursalAsync(CancellationToken ct) => Task.FromResult(ZonaHoraria);

    /// <summary>Nombre que devuelve <see cref="ObtenerDatosTicketSucursalAsync"/>.</summary>
    public string NombreSucursal { get; set; } = "SUCURSAL CENTRO";

    public Task<Restaurante.Application.Features.Impresion.Tickets.DatosTicketSucursal> ObtenerDatosTicketSucursalAsync(CancellationToken ct) =>
        Task.FromResult(new Restaurante.Application.Features.Impresion.Tickets.DatosTicketSucursal(NombreSucursal, ZonaHoraria));

    public void DescartarCambios()
    {
    }

    public void Agregar(Pedido pedido) => almacen.PedidosPendientes.Add(pedido);

    public async Task<T> EnTransaccionAsync<T>(Func<CancellationToken, Task<T>> trabajo, CancellationToken ct)
    {
        var antes = almacen.Capturar();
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
            almacen.DescartarPendientes();
            throw new PedidoDuplicadoException();
        }

        almacen.Confirmar();
        return Task.CompletedTask;
    }
}

public sealed class ConsentimientoRepositoryEnMemoria(AlmacenPedidos almacen) : IConsentimientoRepository
{
    public void Agregar(Consentimiento consentimiento) => almacen.ConsentimientosPendientes.Add(consentimiento);
}

/// <summary>
/// Doble por petición de <see cref="IVerificacionPedidoRepository"/> que emula los filtros globales: las
/// verificaciones se ven sólo en el restaurante y la sucursal del contexto; el conteo de envíos, en el restaurante.
/// El contexto se lee en cada consulta porque los middlewares lo fijan después de crear el ámbito.
/// </summary>
public sealed class VerificacionPedidoRepositoryEnMemoria(
    AlmacenPedidos almacen, IContextoRestaurante restaurante, IContextoSucursal sucursal) : IVerificacionPedidoRepository
{
    public Task<VerificacionPedido?> ObtenerPorPedidoAsync(Guid pedidoId, CancellationToken ct) =>
        Task.FromResult(almacen.Verificaciones.FirstOrDefault(v =>
            v.PedidoId == pedidoId && v.RestauranteId == restaurante.RestauranteId && v.SucursalId == sucursal.SucursalId));

    public void Agregar(VerificacionPedido verificacion) => almacen.VerificacionesPendientes.Add(verificacion);

    public void RegistrarEnvio(EnvioCodigo envio) => almacen.EnviosPendientes.Add(envio);

    public Task<int> ContarEnviosRecientesAsync(string telefono, DateTimeOffset desde, CancellationToken ct) =>
        Task.FromResult(almacen.Envios.Count(e =>
            e.RestauranteId == restaurante.RestauranteId && e.Telefono == telefono && e.Exito && e.EnviadoEn >= desde));

    public Task GuardarCambiosAsync(CancellationToken ct)
    {
        almacen.Confirmar();
        return Task.CompletedTask;
    }

    public void Recargar() => almacen.DescartarPendientes();
}

/// <summary>
/// Enviador de WhatsApp de prueba, compartido por todas las peticiones: guarda los mensajes enviados; con
/// <see cref="Fallar"/> devuelve <c>false</c> y con <see cref="Lanzar"/> lanza una excepción.
/// </summary>
public sealed class EnviadorWhatsAppPrueba : IEnviadorWhatsApp
{
    private readonly Lock _cerrojo = new();
    private readonly List<(string NumeroSucursal, string TelefonoCliente, string Texto)> _mensajes = new();

    public IReadOnlyList<(string NumeroSucursal, string TelefonoCliente, string Texto)> Mensajes
    {
        get
        {
            lock (_cerrojo)
            {
                return [.. _mensajes];
            }
        }
    }

    private readonly List<(OrigenWhatsApp Origen, string TelefonoCliente, AvisoWhatsApp Aviso)> _avisos = new();

    /// <summary>Cada llamada recibida, también las que fallan o lanzan (031).</summary>
    public IReadOnlyList<(OrigenWhatsApp Origen, string TelefonoCliente, AvisoWhatsApp Aviso)> Avisos
    {
        get
        {
            lock (_cerrojo)
            {
                return [.. _avisos];
            }
        }
    }

    public bool Fallar { get; set; }

    public bool Lanzar { get; set; }

    public Task<bool> EnviarAsync(OrigenWhatsApp origen, string telefonoCliente, AvisoWhatsApp aviso, CancellationToken ct)
    {
        lock (_cerrojo)
        {
            _avisos.Add((origen, telefonoCliente, aviso));
        }

        var texto = aviso.TextoSimulado();
        if (Lanzar)
        {
            throw new InvalidOperationException("Fallo simulado al enviar: " + texto);
        }

        if (Fallar)
        {
            return Task.FromResult(false);
        }

        lock (_cerrojo)
        {
            _mensajes.Add((origen.NumeroVisible, telefonoCliente, texto));
        }

        return Task.FromResult(true);
    }
}
