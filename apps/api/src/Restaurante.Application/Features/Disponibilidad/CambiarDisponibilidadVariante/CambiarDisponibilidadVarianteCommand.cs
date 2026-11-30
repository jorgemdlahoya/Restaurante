using MediatR;

namespace Restaurante.Application.Features.Disponibilidad.CambiarDisponibilidadVariante;

/// <summary>Estado de agotada de una variante en la sucursal del contexto.</summary>
public sealed record DisponibilidadVarianteEstadoDto(Guid Id, bool Agotada);

public sealed record CambiarDisponibilidadVarianteCommand(Guid VarianteId, bool? Agotada)
    : IRequest<DisponibilidadVarianteEstadoDto>;
