using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.GruposModificadores;
using Restaurante.Application.Features.GruposModificadores.EliminarGrupo;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Tests.Features.GruposModificadores;

public class EliminarGrupoTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private readonly ContextoRestauranteFalso _contexto = new(RestauranteId);
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly RelojFijo _reloj = new();

    public EliminarGrupoTests() => _grupos = new(_contexto);

    private GrupoModificadores Sembrar(string nombre, Guid? restauranteId = null)
    {
        var grupo = GrupoModificadores.Crear(
            restauranteId ?? RestauranteId, new DatosGrupoModificadores(nombre, 0, 3), _reloj.Ahora);
        _grupos.Agregar(grupo);
        return grupo;
    }

    private EliminarGrupoHandler Handler() => new(_grupos, _reloj);

    [Fact(DisplayName = "009/RF-07: eliminar un grupo sin vínculos lo marca eliminado y libera el nombre")]
    public async Task EliminaSinVinculosYLiberaElNombre()
    {
        var grupo = Sembrar("Salsas");

        await Handler().Handle(new EliminarGrupoCommand(grupo.Id), CancellationToken.None);

        Assert.Equal(_reloj.Ahora, grupo.EliminadaEn);
        Assert.Equal(1, _grupos.GuardadosLlamados);
        Assert.False(await _grupos.ExisteNombreAsync("salsas", null, CancellationToken.None));
    }

    [Fact(DisplayName = "009/RF-08: un grupo vinculado a un platillo o a una variante da conflicto y no se elimina")]
    public async Task GrupoEnUsoDaConflicto()
    {
        var dePlatillo = Sembrar("Salsas");
        var deVariante = Sembrar("Extras");
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, dePlatillo.Id, Guid.NewGuid(), _reloj.Ahora));
        _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, deVariante.Id, Guid.NewGuid(), _reloj.Ahora));

        foreach (var grupo in new[] { dePlatillo, deVariante })
        {
            var ex = await Assert.ThrowsAsync<ConflictoException>(() =>
                Handler().Handle(new EliminarGrupoCommand(grupo.Id), CancellationToken.None));
            Assert.Equal(MensajesGrupo.EnUso, ex.Message);
            Assert.Null(grupo.EliminadaEn);
        }

        Assert.Equal(0, _grupos.GuardadosLlamados);
    }

    [Fact(DisplayName = "009/RF-09: eliminar un grupo inexistente, eliminado o de otro restaurante lanza no encontrado")]
    public async Task NoDisponibleLanzaNoEncontrado()
    {
        var eliminado = Sembrar("Borrado");
        eliminado.Eliminar(_reloj.Ahora);
        var ajeno = Sembrar("Ajeno", Guid.NewGuid());

        foreach (var id in new[] { Guid.NewGuid(), eliminado.Id, ajeno.Id })
        {
            var ex = await Assert.ThrowsAsync<NoEncontradoException>(() =>
                Handler().Handle(new EliminarGrupoCommand(id), CancellationToken.None));
            Assert.Equal(MensajesGrupo.NoEncontrado, ex.Message);
        }

        Assert.Null(ajeno.EliminadaEn);
    }
}
