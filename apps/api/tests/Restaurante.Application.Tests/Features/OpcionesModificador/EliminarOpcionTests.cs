using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.OpcionesModificador;
using Restaurante.Application.Features.OpcionesModificador.CrearOpcion;
using Restaurante.Application.Features.OpcionesModificador.EliminarOpcion;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Tests.Features.OpcionesModificador;

public class EliminarOpcionTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private readonly ContextoRestauranteFalso _contexto = new(RestauranteId);
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly OpcionModificadorRepositoryEnMemoria _opciones;
    private readonly RelojFijo _reloj = new();
    private readonly GrupoModificadores _grupo;

    public EliminarOpcionTests()
    {
        _grupos = new(_contexto);
        _opciones = new(_contexto);
        _grupo = GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores("Extras", 0, 3), _reloj.Ahora);
        _grupos.Agregar(_grupo);
    }

    private OpcionModificador SembrarOpcion(string nombre)
    {
        var opcion = OpcionModificador.Crear(
            RestauranteId, _grupo.Id, new DatosOpcionModificador(nombre, 0m, 1), _reloj.Ahora);
        _opciones.Agregar(opcion);
        return opcion;
    }

    private EliminarOpcionHandler Handler() => new(_grupos, _opciones, _reloj);

    [Fact(DisplayName = "011/RF-08: eliminar marca la opción como eliminada, la quita de la lista y libera el nombre")]
    public async Task EliminaYLiberaElNombre()
    {
        var opcion = SembrarOpcion("Huevo");

        await Handler().Handle(new EliminarOpcionCommand(opcion.Id), CancellationToken.None);

        Assert.Equal(_reloj.Ahora, opcion.EliminadaEn);
        Assert.Equal(1, _opciones.GuardadosLlamados);
        Assert.Empty(await _opciones.ListarPorGrupoAsync(_grupo.Id, CancellationToken.None));
        Assert.False(await _opciones.ExisteNombreAsync(_grupo.Id, "huevo", null, CancellationToken.None));
        await new CrearOpcionHandler(_grupos, _opciones, new ComprobadorUnicidadOpcion(_opciones), _reloj, _contexto)
            .Handle(new CrearOpcionCommand(_grupo.Id, new DatosOpcionDto("Huevo", 0m, 1)), CancellationToken.None);
    }

    [Fact(DisplayName = "011/RF-09: eliminar una opción inexistente, eliminada, de un grupo eliminado o de otro restaurante lanza Opción no encontrada")]
    public async Task NoDisponibleLanzaNoEncontrado()
    {
        var eliminada = SembrarOpcion("Borrada");
        eliminada.Eliminar(_reloj.Ahora);
        var grupoEliminado = GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores("Borrado", 0, 3), _reloj.Ahora);
        _grupos.Agregar(grupoEliminado);
        var huerfana = OpcionModificador.Crear(
            RestauranteId, grupoEliminado.Id, new DatosOpcionModificador("Huérfana", 0m, 1), _reloj.Ahora);
        _opciones.Agregar(huerfana);
        grupoEliminado.Eliminar(_reloj.Ahora);
        var ajena = OpcionModificador.Crear(
            Guid.NewGuid(), Guid.NewGuid(), new DatosOpcionModificador("Ajena", 0m, 1), _reloj.Ahora);
        _opciones.Agregar(ajena);

        foreach (var id in new[] { Guid.NewGuid(), eliminada.Id, huerfana.Id, ajena.Id })
        {
            var ex = await Assert.ThrowsAsync<NoEncontradoException>(() =>
                Handler().Handle(new EliminarOpcionCommand(id), CancellationToken.None));
            Assert.Equal("Opción no encontrada", ex.Message);
        }

        Assert.Equal(0, _opciones.GuardadosLlamados);
        Assert.Null(ajena.EliminadaEn);
        Assert.Null(huerfana.EliminadaEn);
    }
}
