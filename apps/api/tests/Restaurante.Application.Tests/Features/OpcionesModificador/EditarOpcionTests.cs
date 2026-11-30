using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.OpcionesModificador;
using Restaurante.Application.Features.OpcionesModificador.CambiarEstadoOpcion;
using Restaurante.Application.Features.OpcionesModificador.EditarOpcion;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Tests.Features.OpcionesModificador;

public class EditarOpcionTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private readonly ContextoRestauranteFalso _contexto = new(RestauranteId);
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly OpcionModificadorRepositoryEnMemoria _opciones;
    private readonly RelojFijo _reloj = new();
    private readonly GrupoModificadores _grupo;

    public EditarOpcionTests()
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

    private OpcionModificador SembrarOpcion(Guid restauranteId, Guid grupoId, string nombre, decimal precio = 0m, int orden = 1)
    {
        var opcion = OpcionModificador.Crear(
            restauranteId, grupoId, new DatosOpcionModificador(nombre, precio, orden), _reloj.Ahora);
        _opciones.Agregar(opcion);
        return opcion;
    }

    private EditarOpcionHandler Editar() => new(_grupos, _opciones, new ComprobadorUnicidadOpcion(_opciones));

    private CambiarEstadoOpcionHandler Estado() => new(_grupos, _opciones);

    [Fact(DisplayName = "011/RF-06: editar guarda los cambios y la propia opción no cuenta como repetida")]
    public async Task EditaYLaPropiaOpcionNoCuentaComoRepetida()
    {
        var opcion = SembrarOpcion(RestauranteId, _grupo.Id, "Huevo", 5m, 1);

        var dto = await Editar().Handle(
            new EditarOpcionCommand(opcion.Id, new DatosOpcionDto("  HUEVO ", 10.5m, 3)), CancellationToken.None);

        Assert.Equal("HUEVO", opcion.Nombre);
        Assert.Equal(10.5m, opcion.PrecioExtra);
        Assert.Equal(3, opcion.Orden);
        Assert.Equal(1, _opciones.GuardadosLlamados);
        Assert.Equal(OpcionDto.Desde(opcion), dto);
    }

    [Fact(DisplayName = "011/RF-06: editar con el nombre de otra opción del grupo lanza conflicto en nombre")]
    public async Task NombreDeOtraOpcionLanzaConflicto()
    {
        SembrarOpcion(RestauranteId, _grupo.Id, "Queso");
        var opcion = SembrarOpcion(RestauranteId, _grupo.Id, "Huevo");

        var ex = await Assert.ThrowsAsync<ConflictoCamposException>(() => Editar().Handle(
            new EditarOpcionCommand(opcion.Id, new DatosOpcionDto("queso", 0m, 1)), CancellationToken.None));

        Assert.Equal([MensajesOpcion.NombreRepetido], ex.Errores["nombre"]);
        Assert.Equal("Huevo", opcion.Nombre);
        Assert.Equal(0, _opciones.GuardadosLlamados);
    }

    [Fact(DisplayName = "011/RF-07: cambiar el estado desactiva y activa la opción")]
    public async Task CambiaElEstado()
    {
        var opcion = SembrarOpcion(RestauranteId, _grupo.Id, "Huevo");

        var desactivada = await Estado().Handle(new CambiarEstadoOpcionCommand(opcion.Id, false), CancellationToken.None);

        Assert.False(opcion.Activa);
        Assert.False(desactivada.Activa);

        var activada = await Estado().Handle(new CambiarEstadoOpcionCommand(opcion.Id, true), CancellationToken.None);

        Assert.True(opcion.Activa);
        Assert.True(activada.Activa);
        Assert.Equal(2, _opciones.GuardadosLlamados);
    }

    [Fact(DisplayName = "011/RF-07: el validador exige el estado")]
    public async Task ElValidadorExigeElEstado()
    {
        var resultado = await new CambiarEstadoOpcionValidator()
            .ValidateAsync(new CambiarEstadoOpcionCommand(Guid.NewGuid(), null));

        var error = Assert.Single(resultado.Errors);
        Assert.Equal("Activa", error.PropertyName);
        Assert.Equal("El estado es obligatorio", error.ErrorMessage);
    }

    [Fact(DisplayName = "011/RF-09: una opción inexistente, eliminada, de un grupo eliminado o de otro restaurante lanza Opción no encontrada")]
    public async Task OpcionNoDisponibleLanzaNoEncontrado()
    {
        var eliminada = SembrarOpcion(RestauranteId, _grupo.Id, "Borrada");
        eliminada.Eliminar(_reloj.Ahora);
        var grupoEliminado = SembrarGrupo(RestauranteId, "Borrado");
        var deGrupoEliminado = SembrarOpcion(RestauranteId, grupoEliminado.Id, "Huérfana");
        grupoEliminado.Eliminar(_reloj.Ahora);
        var ajenoGrupo = SembrarGrupo(Guid.NewGuid(), "Ajeno");
        var ajena = SembrarOpcion(ajenoGrupo.RestauranteId, ajenoGrupo.Id, "Ajena");

        foreach (var id in new[] { Guid.NewGuid(), eliminada.Id, deGrupoEliminado.Id, ajena.Id })
        {
            var editar = await Assert.ThrowsAsync<NoEncontradoException>(() => Editar().Handle(
                new EditarOpcionCommand(id, new DatosOpcionDto("Nuevo", 0m, 1)), CancellationToken.None));
            var estado = await Assert.ThrowsAsync<NoEncontradoException>(() => Estado().Handle(
                new CambiarEstadoOpcionCommand(id, false), CancellationToken.None));
            Assert.Equal("Opción no encontrada", editar.Message);
            Assert.Equal("Opción no encontrada", estado.Message);
        }

        Assert.Equal(0, _opciones.GuardadosLlamados);
        Assert.True(ajena.Activa);
    }
}
