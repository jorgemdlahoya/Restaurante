using MediatR;

namespace Restaurante.Application.Features.Tablero.ObtenerTableroCaja;

/// <summary>Pedidos Confirmada, EnPreparacion y ListaParaEntrega de la sucursal del contexto (017/RF-10).</summary>
public sealed record ObtenerTableroCajaQuery : IRequest<TableroCajaDto>;
