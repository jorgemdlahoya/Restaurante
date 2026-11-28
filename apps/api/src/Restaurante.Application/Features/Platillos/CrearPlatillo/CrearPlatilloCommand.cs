using MediatR;

namespace Restaurante.Application.Features.Platillos.CrearPlatillo;

/// <summary>Alta de platillo; <paramref name="Precio"/> es el de su variante Regular automática (007/RF-01).</summary>
public sealed record CrearPlatilloCommand(Guid CategoriaId, DatosPlatilloDto Datos, decimal? Precio) : IRequest<PlatilloDto>;
