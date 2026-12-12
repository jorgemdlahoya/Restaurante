using Restaurante.Domain.Comun;

namespace Restaurante.Domain.WhatsApp;

public enum TipoMensajeEntrante
{
    Texto,
    RespuestaLista,
    RespuestaBoton,
    Otro,
}

public enum EstadoMensajeEntrante
{
    Pendiente,
    Procesado,
    Fallido,
}

/// <summary>Mensaje que un cliente escribió a una sucursal por WhatsApp, en la bandeja de entrada (023/RF-03, RF-07).</summary>
public sealed class MensajeEntranteWhatsApp : IEntidadDeSucursal
{
    public const int MaxIntentos = 3;

    // Requerido por EF Core.
    private MensajeEntranteWhatsApp()
    {
        IdWhatsApp = string.Empty;
        Telefono = string.Empty;
    }

    private MensajeEntranteWhatsApp(
        Guid restauranteId, Guid sucursalId, string idWhatsApp, string telefono, DateTimeOffset fechaEnvio,
        TipoMensajeEntrante tipo, string? texto, string? idRespuesta, DateTimeOffset recibidoEn)
    {
        Id = Guid.NewGuid();
        RestauranteId = restauranteId;
        SucursalId = sucursalId;
        IdWhatsApp = idWhatsApp;
        Telefono = telefono;
        FechaEnvio = fechaEnvio;
        RecibidoEn = recibidoEn;
        Tipo = tipo;
        Texto = texto;
        IdRespuesta = idRespuesta;
        Estado = EstadoMensajeEntrante.Pendiente;
        Intentos = 0;
    }

    public Guid Id { get; private set; }
    public Guid RestauranteId { get; private set; }
    public Guid SucursalId { get; private set; }
    public string IdWhatsApp { get; private set; }
    public string Telefono { get; private set; }
    public DateTimeOffset FechaEnvio { get; private set; }
    public DateTimeOffset RecibidoEn { get; private set; }
    public TipoMensajeEntrante Tipo { get; private set; }
    public string? Texto { get; private set; }
    public string? IdRespuesta { get; private set; }
    public EstadoMensajeEntrante Estado { get; private set; }
    public int Intentos { get; private set; }
    public DateTimeOffset? ProcesadoEn { get; private set; }

    public static MensajeEntranteWhatsApp Crear(
        Guid restauranteId, Guid sucursalId, string idWhatsApp, string telefono, DateTimeOffset fechaEnvio,
        TipoMensajeEntrante tipo, string? texto, string? idRespuesta, DateTimeOffset recibidoEn)
    {
        if (string.IsNullOrWhiteSpace(idWhatsApp))
        {
            throw new ArgumentException("El id de WhatsApp es obligatorio.", nameof(idWhatsApp));
        }

        TelefonoWhatsApp.ExigirE164(telefono);
        return new MensajeEntranteWhatsApp(
            restauranteId, sucursalId, idWhatsApp, telefono, fechaEnvio, tipo, texto, idRespuesta, recibidoEn);
    }

    public void MarcarProcesado(DateTimeOffset ahora)
    {
        Estado = EstadoMensajeEntrante.Procesado;
        ProcesadoEn = ahora;
    }

    /// <summary>Cuenta un intento fallido; al llegar a <see cref="MaxIntentos"/> el mensaje queda <c>Fallido</c>.</summary>
    public void RegistrarFallo(DateTimeOffset ahora)
    {
        Intentos++;
        if (Intentos >= MaxIntentos)
        {
            Estado = EstadoMensajeEntrante.Fallido;
            ProcesadoEn = ahora;
        }
    }
}
