using MediatR;
using Restaurante.Application.Abstracciones;

namespace Restaurante.Application.Features.GruposModificadores.EditarGrupo;

/// <summary>
/// Edita nombre y regla del grupo; el cambio aplica a todos los platillos que lo usan (009/RF-05). El orden es
/// validación (400), existencia (404) y unicidad del nombre (409).
/// </summary>
public sealed class EditarGrupoHandler(IGrupoModificadoresRepository grupos, ComprobadorUnicidadGrupo unicidad)
    : IRequestHandler<EditarGrupoCommand, GrupoModificadoresDto>
{
    public async Task<GrupoModificadoresDto> Handle(EditarGrupoCommand request, CancellationToken cancellationToken)
    {
        var grupo = await GrupoDelContexto.ObtenerAsync(grupos, request.Id, cancellationToken);

        var datos = request.Datos.ADominio();
        await unicidad.ComprobarAsync(datos.Nombre, grupo.Id, cancellationToken);

        grupo.Editar(datos);
        await grupos.GuardarCambiosAsync(cancellationToken);

        var uso = await grupos.ContarPlatillosQueLoUsanAsync(grupo.Id, cancellationToken);
        var opciones = await grupos.ContarOpcionesActivasAsync(grupo.Id, cancellationToken);
        return GrupoModificadoresDto.Desde(new GrupoConUso(grupo, uso, opciones));
    }
}
