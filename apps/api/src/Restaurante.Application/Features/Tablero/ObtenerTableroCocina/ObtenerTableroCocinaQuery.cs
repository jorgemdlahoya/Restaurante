using MediatR;

namespace Restaurante.Application.Features.Tablero.ObtenerTableroCocina;

/// <summary>Pedidos Confirmada y EnPreparacion de la sucursal del contexto, del más antiguo al más reciente (017/RF-01).</summary>
public sealed record ObtenerTableroCocinaQuery : IRequest<TableroCocinaDto>;
