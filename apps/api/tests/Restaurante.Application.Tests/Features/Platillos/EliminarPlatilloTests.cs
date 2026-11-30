using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Platillos;
using Restaurante.Application.Features.Platillos.EliminarPlatillo;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Tests.Features.Platillos;

public class EliminarPlatilloTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private readonly ContextoRestauranteFalso _contexto = new(RestauranteId);
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly DisponibilidadRepositoryEnMemoria _disponibilidad;
    private readonly RelojFijo _reloj = new();

    public EliminarPlatilloTests()
    {
        _platillos = new(_contexto);
        _variantes = new(_contexto);
        _grupos = new(_contexto, _platillos, _variantes);
        // La sucursal del contexto es otra: las marcas de todas las sucursales deben borrarse igual.
        _disponibilidad = new(new(_contexto), _platillos, _variantes, _contexto, new ContextoSucursalFalso(Guid.NewGuid()));
    }

    private EliminarPlatilloHandler Handler() => new(_platillos, _variantes, _grupos, _disponibilidad, _reloj);

    private Platillo Sembrar(string nombre, Guid? restauranteId = null)
    {
        var platillo = Platillo.Crear(
            restauranteId ?? RestauranteId, Guid.NewGuid(), new DatosPlatillo(nombre, null, null, 1, []), _reloj.Ahora);
        _platillos.Agregar(platillo);
        return platillo;
    }

    [Fact(DisplayName = "006/RF-09: marca el platillo como eliminado con la hora del reloj y guarda sin borrarlo")]
    public async Task MarcaEliminadoYGuarda()
    {
        var p = Sembrar("Pozole");
        var hora = new DateTimeOffset(2031, 5, 6, 7, 8, 9, TimeSpan.Zero);
        _reloj.Ahora = hora;

        await Handler().Handle(new EliminarPlatilloCommand(p.Id), CancellationToken.None);

        Assert.Equal(hora, p.EliminadaEn);
        Assert.Contains(p, _platillos.Platillos);
        Assert.Equal(1, _platillos.GuardadosLlamados);
    }

    [Fact(DisplayName = "006/RF-10: un platillo de otro restaurante lanza no encontrado y no guarda")]
    public async Task OtroRestauranteNoEncontrado()
    {
        var p = Sembrar("Ajeno", Guid.NewGuid());

        var ex = await Assert.ThrowsAsync<NoEncontradoException>(() =>
            Handler().Handle(new EliminarPlatilloCommand(p.Id), CancellationToken.None));

        Assert.Equal(MensajesPlatillo.NoEncontrado, ex.Message);
        Assert.Null(p.EliminadaEn);
        Assert.Equal(0, _platillos.GuardadosLlamados);
    }

    [Fact(DisplayName = "009/RF-15: eliminar un platillo quita sus vínculos y los de sus variantes")]
    public async Task EliminarQuitaSusVinculosYLosDeSusVariantes()
    {
        var p = Sembrar("Pozole");
        var otro = Sembrar("Tacos");
        var v1 = Variante.Crear(RestauranteId, p.Id, new DatosVariante("Chica", 10m, null), _reloj.Ahora);
        var v2 = Variante.Crear(RestauranteId, p.Id, new DatosVariante("Grande", 20m, null), _reloj.Ahora);
        var vAjena = Variante.Crear(RestauranteId, otro.Id, new DatosVariante("Chica", 10m, null), _reloj.Ahora);
        _variantes.Agregar(v1);
        _variantes.Agregar(v2);
        _variantes.Agregar(vAjena);
        var grupo = GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores("Salsas", 0, 2), _reloj.Ahora);
        _grupos.Agregar(grupo);
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, grupo.Id, p.Id, _reloj.Ahora));
        _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, grupo.Id, v1.Id, _reloj.Ahora));
        _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, grupo.Id, v2.Id, _reloj.Ahora));
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, grupo.Id, otro.Id, _reloj.Ahora));
        _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, grupo.Id, vAjena.Id, _reloj.Ahora));

        await Handler().Handle(new EliminarPlatilloCommand(p.Id), CancellationToken.None);

        var restante = Assert.Single(_grupos.VinculosPlatillo);
        Assert.Equal(otro.Id, restante.PlatilloId);
        Assert.Equal(vAjena.Id, Assert.Single(_grupos.VinculosVariante).VarianteId);
        Assert.Equal(1, await _grupos.ContarPlatillosQueLoUsanAsync(grupo.Id, CancellationToken.None));
    }

    [Fact(DisplayName = "010/RF-07: eliminar un platillo borra sus marcas y las de sus variantes en todas las sucursales")]
    public async Task EliminarBorraSusMarcasEnTodasLasSucursales()
    {
        var p = Sembrar("Pozole");
        var otro = Sembrar("Tacos");
        var v1 = Variante.Crear(RestauranteId, p.Id, new DatosVariante("Chica", 10m, null), _reloj.Ahora);
        var v2 = Variante.Crear(RestauranteId, p.Id, new DatosVariante("Grande", 20m, null), _reloj.Ahora);
        var vAjena = Variante.Crear(RestauranteId, otro.Id, new DatosVariante("Chica", 10m, null), _reloj.Ahora);
        _variantes.Agregar(v1);
        _variantes.Agregar(v2);
        _variantes.Agregar(vAjena);
        var centro = Guid.NewGuid();
        var norte = Guid.NewGuid();
        var usuario = Guid.NewGuid();
        foreach (var sucursal in new[] { centro, norte })
        {
            _disponibilidad.Agregar(PlatilloAgotado.Crear(RestauranteId, sucursal, p.Id, usuario, _reloj.Ahora));
            _disponibilidad.Agregar(VarianteAgotada.Crear(RestauranteId, sucursal, v1.Id, usuario, _reloj.Ahora));
        }

        _disponibilidad.Agregar(VarianteAgotada.Crear(RestauranteId, norte, v2.Id, usuario, _reloj.Ahora));
        _disponibilidad.Agregar(PlatilloAgotado.Crear(RestauranteId, centro, otro.Id, usuario, _reloj.Ahora));
        _disponibilidad.Agregar(VarianteAgotada.Crear(RestauranteId, centro, vAjena.Id, usuario, _reloj.Ahora));

        await Handler().Handle(new EliminarPlatilloCommand(p.Id), CancellationToken.None);

        Assert.Equal(otro.Id, Assert.Single(_disponibilidad.PlatillosAgotados).PlatilloId);
        Assert.Equal(vAjena.Id, Assert.Single(_disponibilidad.VariantesAgotadas).VarianteId);
        Assert.Equal(1, _platillos.GuardadosLlamados);
    }

    [Fact(DisplayName = "006/RF-10: un platillo ya eliminado lanza no encontrado")]
    public async Task YaEliminadoNoEncontrado()
    {
        var p = Sembrar("Pozole");
        await Handler().Handle(new EliminarPlatilloCommand(p.Id), CancellationToken.None);

        await Assert.ThrowsAsync<NoEncontradoException>(() =>
            Handler().Handle(new EliminarPlatilloCommand(p.Id), CancellationToken.None));
    }
}
