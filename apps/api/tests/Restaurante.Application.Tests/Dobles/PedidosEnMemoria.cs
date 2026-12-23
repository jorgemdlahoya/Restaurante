using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.WhatsApp.Avisos;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Privacidad;

namespace Restaurante.Application.Tests.Dobles;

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

    public Task<Pedido?> ObtenerPorIdAsync(Guid id, CancellationToken ct)
    {
        var pedido = almacen.Pedidos.FirstOrDefault(p => p.Id == id);
        if (pedido is not null)
        {
            // Como el seguimiento de EF: recuerda lo leído para poder revertirlo con DescartarCambios.
            _leidos[pedido] = (pedido.Estado, pedido.Pagado, pedido.PagadoEn, pedido.AvisoListaFallido);
        }

        return Task.FromResult(pedido);
    }

    private readonly Dictionary<Pedido, (EstadoPedido Estado, bool Pagado, DateTimeOffset? PagadoEn, bool Aviso)> _leidos = new();

    /// <summary>Guardados que chocarán seguidos con <see cref="ConflictoConcurrenciaException"/> (017/RNF-05).</summary>
    public int ChoquesPendientes { get; set; }

    /// <summary>Guardados que se hicieron con éxito.</summary>
    public int Guardados { get; private set; }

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
        Task.FromResult(almacen.Pedidos
            .Where(p => p.RestauranteId == restauranteId && p.TelefonoCliente == telefono
                && EstadosConNombreRecordable.Contains(p.Estado))
            .OrderByDescending(p => p.CreadoEn)
            .Select(p => (string?)p.NombreCliente)
            .FirstOrDefault());

    /// <summary>
    /// Sucursal del contexto que acota <see cref="ContarDeCanalDesdeAsync"/>; sin valor cuenta todas (este doble no
    /// tiene contexto de sucursal).
    /// </summary>
    public Guid? SucursalContexto { get; set; }

    public Task<int> ContarDeCanalDesdeAsync(string telefono, CanalPedido canal, DateTimeOffset desde, CancellationToken ct) =>
        Task.FromResult(almacen.Pedidos.Count(p =>
            (SucursalContexto is null || p.SucursalId == SucursalContexto) && p.TelefonoCliente == telefono
            && p.Canal == canal && p.CreadoEn > desde));

    /// <summary>Zona que devuelve <see cref="ObtenerZonaHorariaSucursalAsync"/>.</summary>
    public string ZonaHoraria { get; set; } = "America/Mexico_City";

    /// <summary>Estados pedidos en la última llamada a <see cref="ListarActivosAsync"/>.</summary>
    public IReadOnlyCollection<EstadoPedido> EstadosSolicitados { get; private set; } = [];

    public Task<IReadOnlyList<Pedido>> ListarActivosAsync(IReadOnlyCollection<EstadoPedido> estados, CancellationToken ct)
    {
        EstadosSolicitados = [.. estados];
        return Task.FromResult<IReadOnlyList<Pedido>>(
            [.. almacen.Pedidos.Where(p => estados.Contains(p.Estado)).OrderBy(p => p.CreadoEn)]);
    }

    public Task<string> ObtenerZonaHorariaSucursalAsync(CancellationToken ct) => Task.FromResult(ZonaHoraria);

    /// <summary>Nombre que devuelve <see cref="ObtenerDatosTicketSucursalAsync"/>.</summary>
    public string NombreSucursal { get; set; } = "SUCURSAL CENTRO";

    /// <summary>Veces que se pidieron los datos de la sucursal para un ticket.</summary>
    public int ConsultasDatosTicket { get; private set; }

    public Task<Restaurante.Application.Features.Impresion.Tickets.DatosTicketSucursal> ObtenerDatosTicketSucursalAsync(CancellationToken ct)
    {
        ConsultasDatosTicket++;
        return Task.FromResult(new Restaurante.Application.Features.Impresion.Tickets.DatosTicketSucursal(NombreSucursal, ZonaHoraria));
    }

    public void DescartarCambios()
    {
        foreach (var (pedido, (estado, pagado, pagadoEn, aviso)) in _leidos)
        {
            typeof(Pedido).GetProperty(nameof(Pedido.AvisoListaFallido))!.SetValue(pedido, aviso);
            typeof(Pedido).GetProperty(nameof(Pedido.Estado))!.SetValue(pedido, estado);
            typeof(Pedido).GetProperty(nameof(Pedido.Pagado))!.SetValue(pedido, pagado);
            typeof(Pedido).GetProperty(nameof(Pedido.PagadoEn))!.SetValue(pedido, pagadoEn);
        }

        _leidos.Clear();
        AlDescartar?.Invoke();
        AlDescartar = null;
    }

    /// <summary>Se ejecuta (una vez) tras descartar los cambios: emula lo que otro proceso guardó entre tanto.</summary>
    public Action? AlDescartar { get; set; }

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
        if (ChoquesPendientes > 0)
        {
            ChoquesPendientes--;
            throw new ConflictoConcurrenciaException(new InvalidOperationException("conflicto simulado"));
        }

        if (almacen.PedidosPendientes.Any(nuevo => almacen.Pedidos.Any(
                p => p.SucursalId == nuevo.SucursalId && p.ClaveIdempotencia == nuevo.ClaveIdempotencia)))
        {
            almacen.DescartarPendientes();
            throw new PedidoDuplicadoException();
        }

        almacen.Confirmar();
        Guardados++;
        _leidos.Clear();
        AlGuardar?.Invoke();
        return Task.CompletedTask;
    }

    /// <summary>Se ejecuta tras cada guardado con éxito (p. ej. para cancelar la petición justo después del commit).</summary>
    public Action? AlGuardar { get; set; }
}

public sealed class ConsentimientoRepositoryEnMemoria(AlmacenPedidos almacen) : IConsentimientoRepository
{
    public void Agregar(Consentimiento consentimiento) => almacen.ConsentimientosPendientes.Add(consentimiento);
}

/// <summary>
/// Doble de <see cref="IVerificacionPedidoRepository"/> sobre el almacén compartido: guardar confirma también lo
/// pendiente de los pedidos (mismo contexto). Cuenta los envíos con éxito del restaurante del contexto.
/// </summary>
public sealed class VerificacionPedidoRepositoryEnMemoria(AlmacenPedidos almacen, IContextoRestaurante contexto)
    : IVerificacionPedidoRepository
{
    /// <summary>Si es verdadero, el siguiente guardado lanza <see cref="ConflictoConcurrenciaException"/>.</summary>
    public bool ChocarAlGuardar { get; set; }

    /// <summary>
    /// Guardados que chocarán seguidos (además de <see cref="ChocarAlGuardar"/>); cada choque ejecuta
    /// <see cref="AlChocar"/>, que emula lo que otro proceso escribió antes (p. ej. la expiración masiva).
    /// </summary>
    public int ChoquesPendientes { get; set; }

    public Action? AlChocar { get; set; }

    public int Choques { get; private set; }

    public int Recargas { get; private set; }

    public int Guardados { get; private set; }

    public Task<VerificacionPedido?> ObtenerPorPedidoAsync(Guid pedidoId, CancellationToken ct) =>
        Task.FromResult(almacen.Verificaciones.FirstOrDefault(v => v.PedidoId == pedidoId));

    public void Agregar(VerificacionPedido verificacion) => almacen.VerificacionesPendientes.Add(verificacion);

    public void RegistrarEnvio(EnvioCodigo envio) => almacen.EnviosPendientes.Add(envio);

    public Task<int> ContarEnviosRecientesAsync(string telefono, DateTimeOffset desde, CancellationToken ct) =>
        Task.FromResult(almacen.Envios.Count(e =>
            e.RestauranteId == contexto.RestauranteId && e.Telefono == telefono && e.Exito && e.EnviadoEn >= desde));

    public Task GuardarCambiosAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (ChocarAlGuardar || ChoquesPendientes > 0)
        {
            if (ChocarAlGuardar)
            {
                ChocarAlGuardar = false;
            }
            else
            {
                ChoquesPendientes--;
            }

            Choques++;
            almacen.DescartarPendientes();
            AlChocar?.Invoke();
            throw new ConflictoConcurrenciaException(new InvalidOperationException("conflicto simulado"));
        }

        Guardados++;
        almacen.Confirmar();
        return Task.CompletedTask;
    }

    public void Recargar()
    {
        Recargas++;
        almacen.DescartarPendientes();
    }
}

/// <summary>
/// Enviador de WhatsApp de prueba: guarda los mensajes; con <see cref="Fallar"/> devuelve <c>false</c> y con
/// <see cref="Lanzar"/> lanza una excepción cuyo mensaje contiene el texto (para comprobar que no llega al log).
/// </summary>
public sealed class EnviadorWhatsAppPrueba : IEnviadorWhatsApp
{
    public List<(string NumeroSucursal, string TelefonoCliente, string Texto)> Mensajes { get; } = new();

    /// <summary>Cada llamada recibida, también las que fallan o lanzan (031).</summary>
    public List<(OrigenWhatsApp Origen, string TelefonoCliente, AvisoWhatsApp Aviso)> Avisos { get; } = new();

    public bool Fallar { get; set; }

    public bool Lanzar { get; set; }

    /// <summary>Lanza <see cref="TaskCanceledException"/>, como un <c>HttpClient</c> que agota su tiempo.</summary>
    public bool AgotarTiempo { get; set; }

    public Task<bool> EnviarAsync(OrigenWhatsApp origen, string telefonoCliente, AvisoWhatsApp aviso, CancellationToken ct)
    {
        // Como un cliente HTTP real: un token cancelado aborta el envío.
        ct.ThrowIfCancellationRequested();
        Avisos.Add((origen, telefonoCliente, aviso));
        var texto = aviso.TextoSimulado();
        if (Lanzar)
        {
            throw new InvalidOperationException("Fallo simulado al enviar: " + texto);
        }

        if (AgotarTiempo)
        {
            throw new TaskCanceledException("Tiempo agotado al enviar: " + texto);
        }

        if (Fallar)
        {
            return Task.FromResult(false);
        }

        Mensajes.Add((origen.NumeroVisible, telefonoCliente, texto));
        return Task.FromResult(true);
    }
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
