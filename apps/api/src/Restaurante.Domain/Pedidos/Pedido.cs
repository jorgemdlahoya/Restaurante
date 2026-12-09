using Restaurante.Domain.Comun;

namespace Restaurante.Domain.Pedidos;

/// <summary>Pedido de una sucursal; nace pendiente de confirmación y conserva copias de nombres y precios (015/RF-05).</summary>
public sealed class Pedido : IEntidadDeSucursal
{
    private readonly List<LineaPedido> _lineas = new();

    // Requerido por EF Core.
    private Pedido()
    {
        NombreCliente = string.Empty;
        TelefonoCliente = string.Empty;
    }

    private Pedido(
        Guid restauranteId, Guid sucursalId, int numero, DateOnly fechaLocal, CanalPedido canal,
        string nombreCliente, string telefonoCliente, IReadOnlyList<LineaValidada> lineas,
        Guid claveIdempotencia, DateTimeOffset ahora)
    {
        Id = Guid.NewGuid();
        RestauranteId = restauranteId;
        SucursalId = sucursalId;
        Numero = numero;
        FechaLocal = fechaLocal;
        Canal = canal;
        Estado = EstadoPedido.PendienteConfirmacion;
        NombreCliente = nombreCliente;
        TelefonoCliente = telefonoCliente;
        ClaveIdempotencia = claveIdempotencia;
        CreadoEn = ahora;
        for (var i = 0; i < lineas.Count; i++)
        {
            _lineas.Add(LineaPedido.Desde(i + 1, lineas[i]));
        }

        Total = _lineas.Sum(l => l.Subtotal);
    }

    public Guid Id { get; private set; }
    public Guid RestauranteId { get; private set; }
    public Guid SucursalId { get; private set; }
    public int Numero { get; private set; }
    public DateOnly FechaLocal { get; private set; }
    public CanalPedido Canal { get; private set; }
    public EstadoPedido Estado { get; private set; }
    public string NombreCliente { get; private set; }
    public string TelefonoCliente { get; private set; }
    public decimal Total { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }
    public Guid ClaveIdempotencia { get; private set; }
    public IReadOnlyList<LineaPedido> Lineas => _lineas;

    /// <summary>Crea el pedido; nombre y teléfono deben venir ya normalizados, y debe haber al menos una línea.</summary>
    public static Pedido Crear(
        Guid restauranteId, Guid sucursalId, int numero, DateOnly fechaLocal, CanalPedido canal,
        string nombreCliente, string telefonoCliente, IReadOnlyList<LineaValidada> lineas,
        Guid claveIdempotencia, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (lineas.Count == 0)
        {
            throw new ArgumentException("El pedido necesita al menos una línea.", nameof(lineas));
        }

        if (nombreCliente is null || Pedidos.NombreCliente.Errores(nombreCliente).Count > 0 || nombreCliente != nombreCliente.Trim())
        {
            throw new ArgumentException("El nombre del cliente debe venir válido y normalizado.", nameof(nombreCliente));
        }

        if (!Consentimiento.EsTelefonoE164(telefonoCliente))
        {
            throw new ArgumentException("El teléfono del cliente debe venir normalizado (E.164).", nameof(telefonoCliente));
        }

        return new Pedido(restauranteId, sucursalId, numero, fechaLocal, canal, nombreCliente, telefonoCliente,
            lineas, claveIdempotencia, ahora);
    }
}
