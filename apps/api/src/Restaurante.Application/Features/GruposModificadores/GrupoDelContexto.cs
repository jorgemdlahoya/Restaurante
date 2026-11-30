using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.GruposModificadores;

/// <summary>Resolución común del grupo a modificar (009/RF-09).</summary>
internal static class GrupoDelContexto
{
    /// <summary>El grupo no eliminado del restaurante del contexto; si no, <see cref="NoEncontradoException"/>.</summary>
    public static async Task<GrupoModificadores> ObtenerAsync(
        IGrupoModificadoresRepository grupos, Guid id, CancellationToken ct) =>
        await grupos.ObtenerPorIdAsync(id, ct) ?? throw new NoEncontradoException(MensajesGrupo.NoEncontrado);
}
