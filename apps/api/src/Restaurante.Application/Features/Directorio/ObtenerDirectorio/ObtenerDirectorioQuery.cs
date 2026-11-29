using MediatR;

namespace Restaurante.Application.Features.Directorio.ObtenerDirectorio;

/// <summary>Sucursales activas del restaurante del contexto, por nombre, con su estado de atención (008/RF-01, RF-02).</summary>
public sealed record ObtenerDirectorioQuery : IRequest<IReadOnlyList<DirectorioSucursalDto>>;
