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
    public bool Pagado { get; private set; }
    public DateTimeOffset? PagadoEn { get; private set; }
    public DateTimeOffset? CanceladoEn { get; private set; }
    public Guid? CanceladoPorUsuarioId { get; private set; }
    public string? MotivoCancelacion { get; private set; }

    /// <summary>Verdadero si el aviso de orden lista por WhatsApp no pudo enviarse (020/RF-05).</summary>
    public bool AvisoListaFallido { get; private set; }

    /// <summary>Marca el aviso de orden lista como fallido; es idempotente y válido en cualquier estado (020/RF-05).</summary>
    public void MarcarAvisoListaFallido() => AvisoListaFallido = true;

    public IReadOnlyList<LineaPedido> Lineas => _lineas;

    /// <summary>Tiempo que el cliente tiene para confirmar el pedido con su código (016/RF-13).</summary>
    public static readonly TimeSpan PlazoConfirmacion = TimeSpan.FromMinutes(15);

    public DateTimeOffset LimiteConfirmacion => CreadoEn + PlazoConfirmacion;

    /// <summary>El pedido vence estrictamente después del límite de confirmación.</summary>
    public bool VencioConfirmacion(DateTimeOffset ahora) => ahora > LimiteConfirmacion;

    /// <summary>Pendiente → Confirmada; confirmar uno ya confirmado no cambia nada (016/RF-05).</summary>
    public void Confirmar()
    {
        if (Estado == EstadoPedido.Confirmada)
        {
            return;
        }

        if (Estado != EstadoPedido.PendienteConfirmacion)
        {
            throw new TransicionInvalidaException(Estado, EstadoPedido.Confirmada);
        }

        Estado = EstadoPedido.Confirmada;
    }

    /// <summary>Pendiente → Expirada; el llamador verifica antes con <see cref="VencioConfirmacion"/> (016/RF-12).</summary>
    public void Expirar()
    {
        if (Estado != EstadoPedido.PendienteConfirmacion)
        {
            throw new TransicionInvalidaException(Estado, EstadoPedido.Expirada);
        }

        Estado = EstadoPedido.Expirada;
    }

    /// <summary>Confirmada → EnPreparacion; repetirlo no cambia nada (017/RF-06).</summary>
    public void IniciarPreparacion()
    {
        if (Estado == EstadoPedido.EnPreparacion)
        {
            return;
        }

        if (Estado != EstadoPedido.Confirmada)
        {
            throw new TransicionInvalidaException(Estado, EstadoPedido.EnPreparacion);
        }

        Estado = EstadoPedido.EnPreparacion;
    }

    /// <summary>EnPreparacion → ListaParaEntrega; repetirlo no cambia nada (017/RF-07).</summary>
    public void MarcarLista()
    {
        if (Estado == EstadoPedido.ListaParaEntrega)
        {
            return;
        }

        if (Estado != EstadoPedido.EnPreparacion)
        {
            throw new TransicionInvalidaException(Estado, EstadoPedido.ListaParaEntrega);
        }

        Estado = EstadoPedido.ListaParaEntrega;
    }

    /// <summary>Cobra un pedido activo; si ya estaba pagado conserva la primera fecha (017/RF-13).</summary>
    public void MarcarPagado(DateTimeOffset ahora)
    {
        if (Estado is not (EstadoPedido.Confirmada or EstadoPedido.EnPreparacion or EstadoPedido.ListaParaEntrega))
        {
            throw new PedidoNoCobrableException();
        }

        if (Pagado)
        {
            return;
        }

        Pagado = true;
        PagadoEn = ahora;
    }

    /// <summary>ListaParaEntrega pagado → Entregada; sin pagar lanza <see cref="PedidoSinPagarException"/> (017/RF-14, RF-15).</summary>
    public void Entregar()
    {
        if (Estado == EstadoPedido.Entregada)
        {
            return;
        }

        if (Estado != EstadoPedido.ListaParaEntrega)
        {
            throw new TransicionInvalidaException(Estado, EstadoPedido.Entregada);
        }

        if (!Pagado)
        {
            throw new PedidoSinPagarException();
        }

        Estado = EstadoPedido.Entregada;
    }

    /// <summary>Motivo guardado cuando el cliente cancela su propio pedido (018/RF-15).</summary>
    public const string MotivoCanceladoPorCliente = "Cancelado por el cliente";

    /// <summary>Máximo de caracteres del motivo de cancelación (018/RF-04).</summary>
    public const int MaxMotivoCancelacion = 200;

    /// <summary>Nuevo o En preparación → Cancelada; conserva el pago y no es idempotente (018/RF-04, RF-05).</summary>
    public void CancelarEnCaja(string motivo, Guid usuarioId, DateTimeOffset ahora)
    {
        if (Estado is not (EstadoPedido.Confirmada or EstadoPedido.EnPreparacion))
        {
            throw new TransicionInvalidaException(Estado, EstadoPedido.Cancelada);
        }

        if (string.IsNullOrWhiteSpace(motivo) || motivo.Length > MaxMotivoCancelacion)
        {
            throw new ArgumentException(
                $"El motivo debe tener entre 1 y {MaxMotivoCancelacion} caracteres.", nameof(motivo));
        }

        Estado = EstadoPedido.Cancelada;
        CanceladoEn = ahora;
        CanceladoPorUsuarioId = usuarioId;
        MotivoCancelacion = motivo;
    }

    /// <summary>Pendiente vigente → Cancelada por el cliente; un vencido o cualquier otro estado lanza (018/RF-15, RF-16).</summary>
    public void CancelarPorCliente(DateTimeOffset ahora)
    {
        if (Estado != EstadoPedido.PendienteConfirmacion || VencioConfirmacion(ahora))
        {
            throw new TransicionInvalidaException(Estado, EstadoPedido.Cancelada);
        }

        Estado = EstadoPedido.Cancelada;
        CanceladoEn = ahora;
        CanceladoPorUsuarioId = null;
        MotivoCancelacion = MotivoCanceladoPorCliente;
    }

    /// <summary>Estado a mostrar: un pendiente vencido cuenta como Expirada aunque aún no se haya persistido (016/RF-13).</summary>
    public EstadoPedido EstadoEfectivo(DateTimeOffset ahora) =>
        Estado == EstadoPedido.PendienteConfirmacion && VencioConfirmacion(ahora) ? EstadoPedido.Expirada : Estado;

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
