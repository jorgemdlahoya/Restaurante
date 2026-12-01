using MediatR;

namespace Restaurante.Application.Features.MenuPublico.ObtenerMenuPublico;

/// <summary>Menú público de la sucursal del contexto: lo que se vende y no está agotado, sin estados; los configurables traen ingredientes, variantes y grupos.</summary>
public sealed record ObtenerMenuPublicoQuery : IRequest<MenuPublicoDto>;
