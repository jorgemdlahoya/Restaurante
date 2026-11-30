using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.GruposModificadores;
using Restaurante.Application.Features.GruposModificadores.CambiarEstadoGrupo;
using Restaurante.Application.Features.GruposModificadores.EditarGrupo;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Tests.Features.GruposModificadores;

public class EditarGrupoTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private readonly ContextoRestauranteFalso _contexto = new(RestauranteId);
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly DateTimeOffset _ahora = new RelojFijo().Ahora;

    public EditarGrupoTests()
    {
        _platillos = new(_contexto);
        _variantes = new(_contexto);
        _grupos = new(_contexto, _platillos, _variantes);
    }

    private GrupoModificadores Sembrar(string nombre, Guid? restauranteId = null, int minimo = 0, int maximo = 3)
    {
        var grupo = GrupoModificadores.Crear(
            restauranteId ?? RestauranteId, new DatosGrupoModificadores(nombre, minimo, maximo), _ahora);
        _grupos.Agregar(grupo);
        return grupo;
    }

    private EditarGrupoHandler Editor() => new(_grupos, new ComprobadorUnicidadGrupo(_grupos));

    private static EditarGrupoCommand Editar(Guid id, string? nombre, int? minimo, int? maximo) =>
        new(id, new DatosGrupoDto(nombre, minimo, maximo));

    [Fact(DisplayName = "009/RF-05: edita nombre y regla y el propio grupo no cuenta como repetido")]
    public async Task EditaYElPropioGrupoNoCuentaComoRepetido()
    {
        var grupo = Sembrar("Salsas");

        var dto = await Editor().Handle(Editar(grupo.Id, " SALSAS ", 1, 2), CancellationToken.None);

        Assert.Equal("SALSAS", grupo.Nombre);
        Assert.Equal(1, grupo.Minimo);
        Assert.Equal(2, grupo.Maximo);
        Assert.Equal(1, _grupos.GuardadosLlamados);
        Assert.Equal(GrupoModificadoresDto.Desde(new(grupo, 0, 0)), dto);
        Assert.True(dto.EsObligatorio);
    }

    [Fact(DisplayName = "009/RF-05: la respuesta lleva los platillos que usan el grupo")]
    public async Task LaRespuestaLlevaElUso()
    {
        var grupo = Sembrar("Salsas");
        var platillo = Platillo.Crear(
            RestauranteId, Guid.NewGuid(), new DatosPlatillo("Taco", null, null, 1, []), _ahora);
        _platillos.Agregar(platillo);
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, grupo.Id, platillo.Id, _ahora));

        var dto = await Editor().Handle(Editar(grupo.Id, "Salsas", 0, 2), CancellationToken.None);

        Assert.Equal(1, dto.PlatillosQueLoUsan);
    }

    [Fact(DisplayName = "009/RF-05: otro grupo con el mismo nombre da conflicto en nombre")]
    public async Task OtroGrupoConElMismoNombreDaConflicto()
    {
        Sembrar("Salsas");
        var otro = Sembrar("Extras");

        var ex = await Assert.ThrowsAsync<ConflictoCamposException>(() =>
            Editor().Handle(Editar(otro.Id, "  salsas", 0, 3), CancellationToken.None));

        Assert.Equal([MensajesGrupo.NombreRepetido], ex.Errores["nombre"]);
        Assert.Equal("Extras", otro.Nombre);
        Assert.Equal(0, _grupos.GuardadosLlamados);
    }

    [Fact(DisplayName = "009/RF-05: el validador de edición informa los campos con claves planas")]
    public async Task ValidadorInformaLosCampos()
    {
        var resultado = await new EditarGrupoValidator().ValidateAsync(Editar(Guid.NewGuid(), "", null, 11));

        var campos = resultado.Errors.Select(e => e.PropertyName.ToLowerInvariant()).Distinct().Order().ToList();
        Assert.Equal(["maximo", "minimo", "nombre"], campos);
    }

    [Fact(DisplayName = "009/RF-09: editar un grupo inexistente, eliminado o de otro restaurante lanza no encontrado")]
    public async Task EditarNoDisponibleLanzaNoEncontrado()
    {
        var eliminado = Sembrar("Borrado");
        eliminado.Eliminar(_ahora);
        var ajeno = Sembrar("Ajeno", Guid.NewGuid());

        foreach (var id in new[] { Guid.NewGuid(), eliminado.Id, ajeno.Id })
        {
            var ex = await Assert.ThrowsAsync<NoEncontradoException>(() =>
                Editor().Handle(Editar(id, "Nuevo", 0, 1), CancellationToken.None));
            Assert.Equal(MensajesGrupo.NoEncontrado, ex.Message);
        }

        Assert.Equal(0, _grupos.GuardadosLlamados);
    }

    [Fact(DisplayName = "009/RF-09: el 404 va antes que el conflicto de nombre")]
    public async Task ElNoEncontradoVaAntesQueElConflicto()
    {
        Sembrar("Salsas");

        await Assert.ThrowsAsync<NoEncontradoException>(() =>
            Editor().Handle(Editar(Guid.NewGuid(), "Salsas", 0, 1), CancellationToken.None));
    }

    [Fact(DisplayName = "009/RF-06: desactiva y activa sin tocar los vínculos")]
    public async Task DesactivaYActivaSinTocarVinculos()
    {
        var grupo = Sembrar("Salsas");
        var platillo = Platillo.Crear(
            RestauranteId, Guid.NewGuid(), new DatosPlatillo("Taco", null, null, 1, []), _ahora);
        _platillos.Agregar(platillo);
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, grupo.Id, platillo.Id, _ahora));
        var handler = new CambiarEstadoGrupoHandler(_grupos);

        var inactivo = await handler.Handle(new(grupo.Id, false), CancellationToken.None);

        Assert.False(inactivo.Activo);
        Assert.False(grupo.Activo);
        Assert.Equal(1, inactivo.PlatillosQueLoUsan);
        Assert.True(await _grupos.TieneVinculosAsync(grupo.Id, CancellationToken.None));

        var activo = await handler.Handle(new(grupo.Id, true), CancellationToken.None);

        Assert.True(activo.Activo);
        Assert.Single(_grupos.VinculosPlatillo);
        Assert.Equal(2, _grupos.GuardadosLlamados);
    }

    [Fact(DisplayName = "009/RF-06: el validador exige el estado")]
    public async Task ValidadorExigeElEstado()
    {
        var resultado = await new CambiarEstadoGrupoValidator().ValidateAsync(new CambiarEstadoGrupoCommand(Guid.NewGuid(), null));

        var error = Assert.Single(resultado.Errors);
        Assert.Equal("Activo", error.PropertyName);
        Assert.Equal("El estado es obligatorio", error.ErrorMessage);
    }

    [Fact(DisplayName = "009/RF-09: cambiar el estado de un grupo no disponible lanza no encontrado")]
    public async Task CambiarEstadoNoDisponibleLanzaNoEncontrado()
    {
        var ajeno = Sembrar("Ajeno", Guid.NewGuid());

        foreach (var id in new[] { Guid.NewGuid(), ajeno.Id })
        {
            await Assert.ThrowsAsync<NoEncontradoException>(() =>
                new CambiarEstadoGrupoHandler(_grupos).Handle(new(id, false), CancellationToken.None));
        }

        Assert.True(ajeno.Activo);
    }
}
