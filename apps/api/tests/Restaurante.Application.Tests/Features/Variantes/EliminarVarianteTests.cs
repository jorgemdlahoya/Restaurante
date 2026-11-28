using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Platillos;
using Restaurante.Application.Features.Platillos.EliminarPlatillo;
using Restaurante.Application.Features.Variantes;
using Restaurante.Application.Features.Variantes.EliminarVariante;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Tests.Features.Variantes;

public class EliminarVarianteTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private readonly ContextoRestauranteFalso _contexto = new(RestauranteId);
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly RelojFijo _reloj = new();

    public EliminarVarianteTests()
    {
        _platillos = new(_contexto);
        _variantes = new(_contexto);
    }

    private EliminarVarianteHandler Handler() => new(_platillos, _variantes, _reloj);

    private Platillo SembrarPlatillo(Guid? restauranteId = null)
    {
        var platillo = Platillo.Crear(
            restauranteId ?? RestauranteId, Guid.NewGuid(), new DatosPlatillo("Agua", null, null, 1, []), _reloj.Ahora);
        _platillos.Agregar(platillo);
        return platillo;
    }

    private Variante SembrarVariante(Guid platilloId, string nombre, Guid? restauranteId = null)
    {
        var variante = Variante.Crear(
            restauranteId ?? RestauranteId, platilloId, new DatosVariante(nombre, 10m, null), _reloj.Ahora);
        _variantes.Agregar(variante);
        return variante;
    }

    [Fact(DisplayName = "007/RF-09: marca la variante como eliminada con la hora del reloj y guarda")]
    public async Task MarcaEliminadaYGuarda()
    {
        var platillo = SembrarPlatillo();
        var variante = SembrarVariante(platillo.Id, "Regular");
        SembrarVariante(platillo.Id, "Grande");
        var hora = new DateTimeOffset(2031, 5, 6, 7, 8, 9, TimeSpan.Zero);
        _reloj.Ahora = hora;

        await Handler().Handle(new EliminarVarianteCommand(variante.Id), CancellationToken.None);

        Assert.Equal(hora, variante.EliminadaEn);
        Assert.Equal(1, _variantes.GuardadosLlamados);
    }

    [Fact(DisplayName = "007/RF-10: la única variante lanza conflicto y no se elimina")]
    public async Task UnicaVarianteLanzaConflicto()
    {
        var platillo = SembrarPlatillo();
        var variante = SembrarVariante(platillo.Id, "Regular");

        var ex = await Assert.ThrowsAsync<UnicaVarianteException>(() =>
            Handler().Handle(new EliminarVarianteCommand(variante.Id), CancellationToken.None));

        Assert.Equal(MensajesVariante.UnicaVariante, ex.Message);
        Assert.Null(variante.EliminadaEn);
        Assert.Equal(0, _variantes.GuardadosLlamados);
    }

    [Fact(DisplayName = "007/RF-10: con una inactiva y otra activa se puede eliminar la activa")]
    public async Task ConInactivaYActivaSePuedeEliminar()
    {
        var platillo = SembrarPlatillo();
        var activa = SembrarVariante(platillo.Id, "Activa");
        SembrarVariante(platillo.Id, "Inactiva").Desactivar();

        await Handler().Handle(new EliminarVarianteCommand(activa.Id), CancellationToken.None);

        Assert.NotNull(activa.EliminadaEn);
    }

    [Fact(DisplayName = "007/RF-11: una variante inexistente, ajena, ya eliminada o de platillo eliminado lanza no encontrado")]
    public async Task NoDisponibleLanzaNoEncontrado()
    {
        var platillo = SembrarPlatillo();
        var eliminada = SembrarVariante(platillo.Id, "Vieja");
        eliminada.Eliminar(_reloj.Ahora);
        var ajena = SembrarVariante(SembrarPlatillo(Guid.NewGuid()).Id, "Ajena", Guid.NewGuid());
        var platilloEliminado = SembrarPlatillo();
        var huerfana = SembrarVariante(platilloEliminado.Id, "Huérfana");
        SembrarVariante(platilloEliminado.Id, "Otra");
        platilloEliminado.Eliminar(_reloj.Ahora);

        foreach (var id in new[] { Guid.NewGuid(), eliminada.Id, ajena.Id, huerfana.Id })
        {
            var ex = await Assert.ThrowsAsync<NoEncontradoException>(() =>
                Handler().Handle(new EliminarVarianteCommand(id), CancellationToken.None));
            Assert.Equal(MensajesVariante.NoEncontrada, ex.Message);
        }

        Assert.Equal(0, _variantes.GuardadosLlamados);
    }

    [Fact(DisplayName = "007/RF-13: eliminar un platillo elimina sus variantes con la misma hora y guarda una vez")]
    public async Task EliminarPlatilloEliminaSusVariantes()
    {
        var platillo = SembrarPlatillo();
        var otro = SembrarPlatillo();
        var uno = SembrarVariante(platillo.Id, "Regular");
        var dos = SembrarVariante(platillo.Id, "Grande");
        var ajeno = SembrarVariante(otro.Id, "Regular");
        var hora = new DateTimeOffset(2031, 5, 6, 7, 8, 9, TimeSpan.Zero);
        _reloj.Ahora = hora;

        await new EliminarPlatilloHandler(_platillos, _variantes, _reloj)
            .Handle(new EliminarPlatilloCommand(platillo.Id), CancellationToken.None);

        Assert.Equal(hora, platillo.EliminadaEn);
        Assert.Equal(hora, uno.EliminadaEn);
        Assert.Equal(hora, dos.EliminadaEn);
        Assert.Null(ajeno.EliminadaEn);
        Assert.Equal(1, _platillos.GuardadosLlamados);
    }
}
