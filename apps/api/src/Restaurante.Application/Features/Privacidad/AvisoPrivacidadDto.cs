namespace Restaurante.Application.Features.Privacidad;

/// <summary>Responsable de los datos personales; nombre comercial y teléfono salen <c>null</c> si no se declararon (014/RF-05).</summary>
public sealed record ResponsableAvisoDto(
    string RazonSocial, string? NombreComercial, string Domicilio, string CorreoContacto, string? TelefonoContacto);

public sealed record SeccionAvisoDto(string Titulo, IReadOnlyList<string> Parrafos);

/// <summary>Aviso de privacidad vigente de un restaurante tal como lo publica la API (014/RF-05).</summary>
public sealed record AvisoPrivacidadDto(
    string Version,
    string FechaActualizacion,
    string Titulo,
    ResponsableAvisoDto Responsable,
    IReadOnlyList<SeccionAvisoDto> Secciones,
    string TextoConsentimiento,
    string TextoBienvenidaWhatsApp);
