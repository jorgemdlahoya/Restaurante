using Restaurante.Domain.Comun;

namespace Restaurante.Domain.WhatsApp;

/// <summary>Mensaje saliente del buzón simulado, con el formato de la Cloud API (023/RF-24).</summary>
public sealed class MensajeBuzonWhatsApp : IEntidadDeSucursal
{
    private static readonly string[] TiposValidos = ["text", "list", "button"];

    // Requerido por EF Core.
    private MensajeBuzonWhatsApp()
    {
        Telefono = string.Empty;
        Tipo = string.Empty;
        Contenido = string.Empty;
    }

    private MensajeBuzonWhatsApp(
        Guid restauranteId, Guid sucursalId, string telefono, string tipo, string contenidoJson, DateTimeOffset ahora)
    {
        Id = Guid.NewGuid();
        RestauranteId = restauranteId;
        SucursalId = sucursalId;
        Telefono = telefono;
        Tipo = tipo;
        Contenido = contenidoJson;
        CreadoEn = ahora;
    }

    public Guid Id { get; private set; }
    public Guid RestauranteId { get; private set; }
    public Guid SucursalId { get; private set; }
    public string Telefono { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }
    public string Tipo { get; private set; }

    /// <summary>JSON del mensaje (columna jsonb).</summary>
    public string Contenido { get; private set; }

    public static MensajeBuzonWhatsApp Crear(
        Guid restauranteId, Guid sucursalId, string telefono, string tipo, string contenidoJson, DateTimeOffset ahora)
    {
        TelefonoWhatsApp.ExigirE164(telefono);

        if (!TiposValidos.Contains(tipo))
        {
            throw new ArgumentException("El tipo debe ser text, list o button.", nameof(tipo));
        }

        if (string.IsNullOrWhiteSpace(contenidoJson))
        {
            throw new ArgumentException("El contenido es obligatorio.", nameof(contenidoJson));
        }

        return new MensajeBuzonWhatsApp(restauranteId, sucursalId, telefono, tipo, contenidoJson, ahora);
    }
}
