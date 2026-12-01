using MediatR;

namespace Restaurante.Application.Features.MenuPublico.ObtenerMenuPublico;

/// <summary>Menú público de la sucursal del contexto: lo que se vende y no está agotado, sin grupos ni estados.</summary>
public sealed record ObtenerMenuPublicoQuery : IRequest<MenuPublicoDto>;
