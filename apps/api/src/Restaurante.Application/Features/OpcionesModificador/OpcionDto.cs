using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.OpcionesModificador;

public sealed record OpcionDto(Guid Id, Guid GrupoId, string Nombre, decimal PrecioExtra, int Orden, bool Activa)
{
    public static OpcionDto Desde(OpcionModificador opcion) =>
        new(opcion.Id, opcion.GrupoId, opcion.Nombre, opcion.PrecioExtra, opcion.Orden, opcion.Activa);
}
