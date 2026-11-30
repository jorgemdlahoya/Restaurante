using MediatR;

namespace Restaurante.Application.Features.Disponibilidad.ObtenerDisponibilidad;

/// <summary>Árbol de categorías, platillos y variantes a la venta con su estado de agotado en la sucursal del contexto.</summary>
public sealed record ObtenerDisponibilidadQuery : IRequest<DisponibilidadDto>;
