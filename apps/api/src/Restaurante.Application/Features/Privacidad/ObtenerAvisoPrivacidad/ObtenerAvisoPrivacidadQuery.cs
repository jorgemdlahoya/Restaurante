using MediatR;

namespace Restaurante.Application.Features.Privacidad.ObtenerAvisoPrivacidad;

/// <summary>Aviso de privacidad vigente del restaurante con ese slug (014/RF-05, RF-06).</summary>
public sealed record ObtenerAvisoPrivacidadQuery(string Slug) : IRequest<AvisoPrivacidadDto>;
