using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.GruposModificadores;
using Restaurante.Application.Features.GruposModificadores.CrearGrupo;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Tests.Features.GruposModificadores;

public class CrearGrupoTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private readonly ContextoRestauranteFalso _contexto = new(RestauranteId);
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly RelojFijo _reloj = new();

    public CrearGrupoTests() => _grupos = new(_contexto);

    private CrearGrupoHandler CrearHandler() => new(_grupos, new ComprobadorUnicidadGrupo(_grupos), _reloj, _contexto);

    private static CrearGrupoCommand Comando(string? nombre, int? minimo, int? maximo) =>
        new(new DatosGrupoDto(nombre, minimo, maximo));

    [Fact(DisplayName = "009/RF-01: crea el grupo activo del restaurante")]
    public async Task CreaElGrupoActivoDelRestaurante()
    {
        var dto = await CrearHandler().Handle(Comando(" Elige 2 guisos ", 2, 2), CancellationToken.None);

        var guardado = Assert.Single(_grupos.Grupos);
        Assert.Equal(RestauranteId, guardado.RestauranteId);
        Assert.True(guardado.Activo);
        Assert.Equal(_reloj.Ahora, guardado.CreadoEn);
        Assert.Equal(1, _grupos.GuardadosLlamados);
        Assert.Equal(GrupoModificadoresDto.Desde(new(guardado, 0, 0)), dto);
        Assert.Equal("Elige 2 guisos", dto.Nombre);
        Assert.Equal(2, dto.Minimo);
        Assert.Equal(2, dto.Maximo);
        Assert.True(dto.EsObligatorio);
        Assert.True(dto.Activo);
        Assert.Equal(0, dto.PlatillosQueLoUsan);
    }

    [Fact(DisplayName = "009/RF-03: un nombre repetido lanza conflicto en nombre sin distinguir mayúsculas ni espacios")]
    public async Task NombreRepetidoLanzaConflictoEnNombre()
    {
        _grupos.Agregar(GrupoModificadores.Crear(
            RestauranteId, new DatosGrupoModificadores("Salsas", 0, 3), _reloj.Ahora));

        var ex = await Assert.ThrowsAsync<ConflictoCamposException>(() =>
            CrearHandler().Handle(Comando("  SALSAS ", 1, 1), CancellationToken.None));

        Assert.Equal([MensajesGrupo.NombreRepetido], ex.Errores["nombre"]);
        Assert.Single(_grupos.Grupos);
        Assert.Equal(0, _grupos.GuardadosLlamados);
    }

    [Fact(DisplayName = "009/RF-03: el mismo nombre en otro restaurante o en un grupo eliminado se acepta")]
    public async Task MismoNombreEnOtroRestauranteOEliminadoSeAcepta()
    {
        _grupos.Agregar(GrupoModificadores.Crear(
            Guid.NewGuid(), new DatosGrupoModificadores("Salsas", 0, 3), _reloj.Ahora));
        var eliminado = GrupoModificadores.Crear(
            RestauranteId, new DatosGrupoModificadores("Salsas", 0, 3), _reloj.Ahora);
        eliminado.Eliminar(_reloj.Ahora);
        _grupos.Agregar(eliminado);

        await CrearHandler().Handle(Comando("Salsas", 0, 3), CancellationToken.None);

        Assert.Equal(3, _grupos.Grupos.Count);
    }

    [Fact(DisplayName = "009/RF-02: el validador informa a la vez nombre, mínimo y máximo con claves planas")]
    public async Task ValidadorInformaTodosLosCamposALaVez()
    {
        var resultado = await new CrearGrupoValidator().ValidateAsync(Comando("", null, 11));

        // FluentValidation nombra "Nombre" a la propiedad; la API lo pasa a camelCase al responder.
        var campos = resultado.Errors.GroupBy(e => e.PropertyName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray(), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(["El nombre es obligatorio"], campos["nombre"]);
        Assert.Equal(["El mínimo es obligatorio"], campos["minimo"]);
        Assert.Equal(["El máximo debe estar entre 1 y 10"], campos["maximo"]);
    }

    [Fact(DisplayName = "009/RF-02: con nombre válido y regla inválida el validador trae mínimo y máximo")]
    public async Task ReglaInvalidaTraeLosDosCampos()
    {
        var resultado = await new CrearGrupoValidator().ValidateAsync(Comando("Ok", 11, 11));

        Assert.Equal(["maximo", "minimo"], resultado.Errors.Select(e => e.PropertyName).Distinct().Order().ToList());
    }
}
