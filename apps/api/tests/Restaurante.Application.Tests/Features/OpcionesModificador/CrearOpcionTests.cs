using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.OpcionesModificador;
using Restaurante.Application.Features.OpcionesModificador.CrearOpcion;
using Restaurante.Application.Features.OpcionesModificador.ListarOpciones;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Tests.Features.OpcionesModificador;

public class CrearOpcionTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private readonly ContextoRestauranteFalso _contexto = new(RestauranteId);
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly OpcionModificadorRepositoryEnMemoria _opciones;
    private readonly RelojFijo _reloj = new();
    private readonly GrupoModificadores _grupo;

    public CrearOpcionTests()
    {
        _grupos = new(_contexto);
        _opciones = new(_contexto);
        _grupo = SembrarGrupo(RestauranteId, "Extras");
    }

    private GrupoModificadores SembrarGrupo(Guid restauranteId, string nombre)
    {
        var grupo = GrupoModificadores.Crear(restauranteId, new DatosGrupoModificadores(nombre, 0, 3), _reloj.Ahora);
        _grupos.Agregar(grupo);
        return grupo;
    }

    private CrearOpcionHandler CrearHandler() =>
        new(_grupos, _opciones, new ComprobadorUnicidadOpcion(_opciones), _reloj, _contexto);

    private static CrearOpcionCommand Comando(Guid grupoId, string? nombre, decimal? precio = 0m, int? orden = 1) =>
        new(grupoId, new DatosOpcionDto(nombre, precio, orden));

    [Fact(DisplayName = "011/RF-01: crea la opción activa del grupo y del restaurante")]
    public async Task CreaLaOpcionActiva()
    {
        var dto = await CrearHandler().Handle(Comando(_grupo.Id, " Huevo extra ", 10.5m, 2), CancellationToken.None);

        var guardada = Assert.Single(_opciones.Opciones);
        Assert.Equal(RestauranteId, guardada.RestauranteId);
        Assert.Equal(_grupo.Id, guardada.GrupoId);
        Assert.True(guardada.Activa);
        Assert.Equal(_reloj.Ahora, guardada.CreadaEn);
        Assert.Equal(1, _opciones.GuardadosLlamados);
        Assert.Equal(OpcionDto.Desde(guardada), dto);
        Assert.Equal("Huevo extra", dto.Nombre);
        Assert.Equal(10.5m, dto.PrecioExtra);
        Assert.Equal(2, dto.Orden);
        Assert.Equal(_grupo.Id, dto.GrupoId);
        Assert.True(dto.Activa);
    }

    [Fact(DisplayName = "011/RF-03: un nombre repetido en el grupo lanza conflicto en nombre sin distinguir mayúsculas ni espacios")]
    public async Task NombreRepetidoLanzaConflictoEnNombre()
    {
        await CrearHandler().Handle(Comando(_grupo.Id, "Huevo"), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<ConflictoCamposException>(() =>
            CrearHandler().Handle(Comando(_grupo.Id, "  HUEVO "), CancellationToken.None));

        Assert.Equal([MensajesOpcion.NombreRepetido], ex.Errores["nombre"]);
        Assert.Single(_opciones.Opciones);
        Assert.Equal(1, _opciones.GuardadosLlamados);
    }

    [Fact(DisplayName = "011/RF-03: el mismo nombre en otro grupo o en una opción eliminada se acepta")]
    public async Task MismoNombreEnOtroGrupoOEliminadaSeAcepta()
    {
        var otro = SembrarGrupo(RestauranteId, "Salsas");
        var eliminada = OpcionModificador.Crear(
            RestauranteId, _grupo.Id, new DatosOpcionModificador("Huevo", 0m, 1), _reloj.Ahora);
        eliminada.Eliminar(_reloj.Ahora);
        _opciones.Agregar(eliminada);
        await CrearHandler().Handle(Comando(otro.Id, "Huevo"), CancellationToken.None);

        await CrearHandler().Handle(Comando(_grupo.Id, "Huevo"), CancellationToken.None);

        Assert.Equal(3, _opciones.Opciones.Count);
    }

    [Fact(DisplayName = "011/RF-03: el doble excluye la opción indicada al comprobar el nombre")]
    public async Task ExisteNombreExcluyeLaOpcionIndicada()
    {
        var dto = await CrearHandler().Handle(Comando(_grupo.Id, "Huevo"), CancellationToken.None);

        Assert.True(await _opciones.ExisteNombreAsync(_grupo.Id, "huevo", null, CancellationToken.None));
        Assert.False(await _opciones.ExisteNombreAsync(_grupo.Id, "huevo", dto.Id, CancellationToken.None));
        Assert.True(await _opciones.ExisteNombreAsync(_grupo.Id, "huevo", Guid.NewGuid(), CancellationToken.None));
    }

    [Fact(DisplayName = "011/RF-04: lista por orden y nombre, con activas e inactivas, sin eliminadas ni de otros grupos")]
    public async Task ListaPorOrdenYNombre()
    {
        var otro = SembrarGrupo(RestauranteId, "Salsas");
        var handler = CrearHandler();
        await handler.Handle(Comando(_grupo.Id, "Tocino", 12m, 2), CancellationToken.None);
        await handler.Handle(Comando(_grupo.Id, "Aguacate", 5m, 2), CancellationToken.None);
        await handler.Handle(Comando(_grupo.Id, "Queso", 0m, 1), CancellationToken.None);
        await handler.Handle(Comando(otro.Id, "Ajeno"), CancellationToken.None);
        _opciones.Opciones.Single(o => o.Nombre == "Tocino").Desactivar();
        _opciones.Opciones.Single(o => o.Nombre == "Ajeno").Eliminar(_reloj.Ahora);

        var lista = await new ListarOpcionesHandler(_grupos, _opciones)
            .Handle(new ListarOpcionesQuery(_grupo.Id), CancellationToken.None);

        Assert.Equal(["Queso", "Aguacate", "Tocino"], lista.Select(o => o.Nombre));
        Assert.Equal([true, true, false], lista.Select(o => o.Activa));
    }

    [Fact(DisplayName = "011/RF-05: un grupo inexistente, eliminado o de otro restaurante lanza Grupo no encontrado")]
    public async Task GrupoNoDisponibleLanzaNoEncontrado()
    {
        var eliminado = SembrarGrupo(RestauranteId, "Borrado");
        eliminado.Eliminar(_reloj.Ahora);
        var ajeno = SembrarGrupo(Guid.NewGuid(), "Ajeno");

        foreach (var id in new[] { Guid.NewGuid(), eliminado.Id, ajeno.Id })
        {
            var crear = await Assert.ThrowsAsync<NoEncontradoException>(() =>
                CrearHandler().Handle(Comando(id, "Huevo"), CancellationToken.None));
            var listar = await Assert.ThrowsAsync<NoEncontradoException>(() =>
                new ListarOpcionesHandler(_grupos, _opciones).Handle(new ListarOpcionesQuery(id), CancellationToken.None));
            Assert.Equal("Grupo no encontrado", crear.Message);
            Assert.Equal("Grupo no encontrado", listar.Message);
        }

        Assert.Empty(_opciones.Opciones);
    }
}
