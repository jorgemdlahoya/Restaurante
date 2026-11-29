using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Directorio;
using Restaurante.Application.Features.Directorio.ObtenerDirectorio;
using Restaurante.Application.Features.Sucursales.EstadoAtencion;
using Restaurante.Application.Tests.Dobles;

namespace Restaurante.Application.Tests.Features.Directorio;

public class ObtenerDirectorioTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();

    private readonly SucursalRepositoryEnMemoria _sucursales = new(new ContextoRestauranteFalso(RestauranteId));
    private readonly EvaluadorFalso _evaluador = new();

    private sealed class EvaluadorFalso : IEstadoAtencionPorSucursal
    {
        public List<(Guid Restaurante, Guid Sucursal)> Llamadas { get; } = [];

        public Task<EstadoAtencionDetalle> CalcularAsync(Guid restauranteId, Guid sucursalId, CancellationToken ct)
        {
            Llamadas.Add((restauranteId, sucursalId));
            return Task.FromResult(new EstadoAtencionDetalle(false, "mañana", "09:00"));
        }
    }

    private Task<IReadOnlyList<DirectorioSucursalDto>> ConsultarAsync() =>
        new ObtenerDirectorioHandler(_sucursales, new ContextoRestauranteFalso(RestauranteId), _evaluador)
            .Handle(new ObtenerDirectorioQuery(), CancellationToken.None);

    [Fact(DisplayName = "008/RF-01: lista sólo las activas del restaurante ordenadas por nombre ordinal")]
    public async Task Lista_activas_ordenadas()
    {
        var zeta = SucursalesDePrueba.Crear(RestauranteId, "zeta", "Zeta", "Z", "+525511111111");
        var alfa = SucursalesDePrueba.Crear(RestauranteId, "alfa", "alfa", "A", "+525522222222");
        var inactiva = SucursalesDePrueba.Crear(RestauranteId, "baja", "Baja", "B", "+525533333333");
        inactiva.Desactivar();
        var ajena = SucursalesDePrueba.Crear(Guid.NewGuid(), "ajena", "Ajena", "J", "+525544444444");
        _sucursales.Sucursales.AddRange([zeta, alfa, inactiva, ajena]);

        var lista = await ConsultarAsync();

        // Ordinal: las mayúsculas anteceden a las minúsculas.
        Assert.Equal(["Zeta", "alfa"], lista.Select(d => d.Nombre));
        Assert.Equal([(RestauranteId, zeta.Id), (RestauranteId, alfa.Id)], _evaluador.Llamadas);
    }

    [Fact(DisplayName = "008/RF-02: el estado sale del texto del directorio y abierta del detalle")]
    public async Task Estado_con_texto_del_directorio()
    {
        _sucursales.Sucursales.Add(SucursalesDePrueba.Crear(RestauranteId, "centro", "Centro", "C", "+525511111111"));

        var d = (await ConsultarAsync()).Single();

        Assert.False(d.Abierta);
        Assert.Equal("Cerrado · abre mañana a las 09:00", d.Estado);
        Assert.Equal("centro", d.Slug);
        Assert.Equal("+525511111111", d.WhatsApp);
        Assert.Equal("Calle 1", d.Direccion);
    }

    [Fact(DisplayName = "008/RF-01: sin sucursales activas devuelve lista vacía")]
    public async Task Sin_activas_vacia()
    {
        Assert.Empty(await ConsultarAsync());
    }
}
