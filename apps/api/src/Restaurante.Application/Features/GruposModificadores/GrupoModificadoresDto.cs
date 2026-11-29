using Restaurante.Application.Abstracciones;

namespace Restaurante.Application.Features.GruposModificadores;

public sealed record GrupoModificadoresDto(
    Guid Id, string Nombre, int Minimo, int Maximo, bool EsObligatorio, bool Activo, int PlatillosQueLoUsan)
{
    public static GrupoModificadoresDto Desde(GrupoConUso grupoConUso)
    {
        var grupo = grupoConUso.Grupo;
        return new(
            grupo.Id, grupo.Nombre, grupo.Minimo, grupo.Maximo, grupo.EsObligatorio, grupo.Activo,
            grupoConUso.PlatillosQueLoUsan);
    }
}
