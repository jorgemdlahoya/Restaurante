using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;

namespace Restaurante.Application.Features.Privacidad.ObtenerAvisoPrivacidad;

public sealed class ObtenerAvisoPrivacidadHandler(IProveedorAvisoPrivacidad proveedor)
    : IRequestHandler<ObtenerAvisoPrivacidadQuery, AvisoPrivacidadDto>
{
    public async Task<AvisoPrivacidadDto> Handle(ObtenerAvisoPrivacidadQuery request, CancellationToken cancellationToken)
    {
        // Mismo criterio que MiddlewareContextoRestaurante: el slug no distingue mayúsculas.
        var aviso = await proveedor.ObtenerAsync(request.Slug.Trim().ToLowerInvariant(), cancellationToken)
            ?? throw new NoEncontradoException(MensajesPrivacidad.NoDisponible);

        // El proveedor sólo entrega avisos que pasaron ValidadorAvisoPrivacidad: los obligatorios no son nulos.
        var responsable = aviso.Responsable!;
        return new AvisoPrivacidadDto(
            aviso.Version!,
            aviso.FechaActualizacion!,
            aviso.Titulo!,
            new ResponsableAvisoDto(
                responsable.RazonSocial!,
                NulaSiVacia(responsable.NombreComercial),
                responsable.Domicilio!,
                responsable.CorreoContacto!,
                NulaSiVacia(responsable.TelefonoContacto)),
            [.. aviso.Secciones!.Select(s => new SeccionAvisoDto(s!.Titulo!, [.. s.Parrafos!.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!)]))],
            aviso.TextoConsentimiento!,
            aviso.TextoBienvenidaWhatsApp!);
    }

    private static string? NulaSiVacia(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto;
}
