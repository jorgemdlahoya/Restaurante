namespace Restaurante.Domain.Privacidad;

/// <summary>Responsable de los datos personales (014/RF-02). Nombre comercial y teléfono son opcionales.</summary>
public sealed record ResponsableAviso(
    string? RazonSocial,
    string? NombreComercial,
    string? Domicilio,
    string? CorreoContacto,
    string? TelefonoContacto);

/// <summary>Sección del aviso: título y párrafos (014/RF-02).</summary>
public sealed record SeccionAviso(string? Titulo, IReadOnlyList<string?>? Parrafos);

/// <summary>
/// Aviso de privacidad de un restaurante, tal como se lee del archivo (formato de P-44). Los campos son anulables
/// porque el archivo puede venir incompleto; <see cref="ValidadorAvisoPrivacidad"/> decide si es publicable.
/// </summary>
public sealed record AvisoPrivacidad(
    string? Version,
    string? FechaActualizacion,
    string? Titulo,
    ResponsableAviso? Responsable,
    IReadOnlyList<SeccionAviso?>? Secciones,
    string? TextoConsentimiento,
    string? TextoBienvenidaWhatsApp);
