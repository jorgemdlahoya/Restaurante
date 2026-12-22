using Restaurante.Domain.Comun;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Domain.Impresion;

/// <summary>
/// Trabajo de impresión de un pedido para una estación. Un dispositivo lo reclama (queda Enviado con vigencia) y
/// luego informa si imprimió (021/RF-14 a RF-17).
/// </summary>
public sealed class TrabajoImpresion : IEntidadDeSucursal
{
    /// <summary>Tiempo que un reclamo bloquea el trabajo para otros dispositivos.</summary>
    public static readonly TimeSpan VigenciaReclamo = TimeSpan.FromMinutes(2);

    // Requerido por EF Core.
    private TrabajoImpresion()
    {
    }

    private TrabajoImpresion(Pedido pedido, EstacionImpresion estacion, DateTimeOffset ahora)
    {
        Id = Guid.NewGuid();
        RestauranteId = pedido.RestauranteId;
        SucursalId = pedido.SucursalId;
        PedidoId = pedido.Id;
        NumeroOrden = pedido.Numero;
        Estacion = estacion;
        Estado = EstadoTrabajoImpresion.Pendiente;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public Guid Id { get; private set; }
    public Guid RestauranteId { get; private set; }
    public Guid SucursalId { get; private set; }
    public Guid PedidoId { get; private set; }
    public int NumeroOrden { get; private set; }
    public EstacionImpresion Estacion { get; private set; }
    public EstadoTrabajoImpresion Estado { get; private set; }
    public int Intentos { get; private set; }
    public Guid? DispositivoId { get; private set; }
    public DateTimeOffset? ReclamadoEn { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }
    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>Verdadero si es una copia pedida a mano y no el ticket original del pedido (030/RF-20).</summary>
    public bool EsReimpresion { get; private set; }

    /// <summary>Usuario que pidió la reimpresión; nulo en el original (030/RF-20).</summary>
    public Guid? SolicitadoPorUsuarioId { get; private set; }

    public static TrabajoImpresion Crear(Pedido pedido, EstacionImpresion estacion, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return new TrabajoImpresion(pedido, estacion, ahora);
    }

    /// <summary>
    /// Crea el trabajo de una reimpresión, Pendiente y sin intentos (030/RF-01). La estación debe ser una sola:
    /// Mostrador o Cocina.
    /// </summary>
    public static TrabajoImpresion CrearReimpresion(Pedido pedido, EstacionImpresion estacion, Guid usuarioId,
        DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (estacion is not (EstacionImpresion.Mostrador or EstacionImpresion.Cocina))
        {
            throw new ArgumentOutOfRangeException(nameof(estacion), estacion, "La estación debe ser Mostrador o Cocina.");
        }

        return new TrabajoImpresion(pedido, estacion, ahora)
        {
            EsReimpresion = true,
            SolicitadoPorUsuarioId = usuarioId,
        };
    }

    /// <summary>
    /// Verdadero si el trabajo sigue esperando impresión: Pendiente o Enviado, con el reclamo vigente o vencido
    /// (030/RF-05). Un Fallido, Impreso o Descartado no espera (030/RF-06).
    /// </summary>
    public bool EstaEsperando() => Estado is EstadoTrabajoImpresion.Pendiente or EstadoTrabajoImpresion.Enviado;

    /// <summary>
    /// Disponible si está Pendiente o Fallido, o si su reclamo venció; un trabajo Impreso o Descartado nunca lo está.
    /// </summary>
    public bool EstaDisponible(DateTimeOffset ahora) => Estado switch
    {
        EstadoTrabajoImpresion.Pendiente or EstadoTrabajoImpresion.Fallido => true,
        EstadoTrabajoImpresion.Enviado => ahora - ReclamadoEn!.Value > VigenciaReclamo,
        EstadoTrabajoImpresion.Impreso or EstadoTrabajoImpresion.Descartado => false,
        _ => false,
    };

    /// <summary>
    /// Descarta el trabajo (el pedido se canceló). Pasa a Descartado desde Pendiente, Fallido o Enviado con reclamo
    /// vencido y devuelve true; no toca un trabajo Impreso, Enviado vigente ni ya Descartado (devuelve false).
    /// </summary>
    public bool Descartar(DateTimeOffset ahora)
    {
        if (Estado is EstadoTrabajoImpresion.Impreso or EstadoTrabajoImpresion.Descartado ||
            !EstaDisponible(ahora))
        {
            return false;
        }

        Estado = EstadoTrabajoImpresion.Descartado;
        ActualizadoEn = ahora;
        return true;
    }

    /// <summary>
    /// Reclama el trabajo para el dispositivo. Devuelve false si ya era suyo y vigente (sin cambios); lanza
    /// <see cref="TrabajoNoDisponibleException"/> si lo tiene vigente otro dispositivo o ya se imprimió.
    /// </summary>
    public bool Reclamar(Guid dispositivoId, DateTimeOffset ahora)
    {
        if (Estado == EstadoTrabajoImpresion.Enviado && DispositivoId == dispositivoId && !EstaDisponible(ahora))
        {
            return false;
        }

        if (!EstaDisponible(ahora))
        {
            throw new TrabajoNoDisponibleException();
        }

        Estado = EstadoTrabajoImpresion.Enviado;
        DispositivoId = dispositivoId;
        ReclamadoEn = ahora;
        ActualizadoEn = ahora;
        Intentos++;
        return true;
    }

    /// <summary>
    /// Registra el resultado del dispositivo que lo reclamó (aunque el reclamo ya haya vencido, mientras nadie lo
    /// retome). Devuelve false si repetía el mismo resultado; lanza <see cref="TrabajoNoReclamadoException"/> si el
    /// trabajo no está reclamado por ese dispositivo.
    /// </summary>
    public bool InformarResultado(Guid dispositivoId, bool impreso, DateTimeOffset ahora)
    {
        var repetido = DispositivoId == dispositivoId &&
            Estado == (impreso ? EstadoTrabajoImpresion.Impreso : EstadoTrabajoImpresion.Fallido);
        if (repetido)
        {
            return false;
        }

        if (Estado != EstadoTrabajoImpresion.Enviado || DispositivoId != dispositivoId)
        {
            throw new TrabajoNoReclamadoException();
        }

        Estado = impreso ? EstadoTrabajoImpresion.Impreso : EstadoTrabajoImpresion.Fallido;
        ActualizadoEn = ahora;
        return true;
    }
}
