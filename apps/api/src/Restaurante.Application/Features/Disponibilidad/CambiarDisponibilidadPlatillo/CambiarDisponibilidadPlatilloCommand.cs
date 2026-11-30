using MediatR;

namespace Restaurante.Application.Features.Disponibilidad.CambiarDisponibilidadPlatillo;

public sealed record CambiarDisponibilidadPlatilloCommand(Guid PlatilloId, bool? Agotado) : IRequest<DisponibilidadPlatilloDto>;
