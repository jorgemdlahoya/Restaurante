using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Directorio;
using Restaurante.Application.Features.Directorio.ObtenerDirectorio;
using Restaurante.Application.Features.Sucursales.EstadoAtencion;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Sucursales;

namespace Restaurante.Application.Tests.Features.Directorio;

public class ObtenerDirectorioTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();

    private readonly SucursalRepositoryEnMemoria _sucursales = new(new ContextoRestauranteFalso(RestauranteId));
    private readonly EvaluadorFalso _evaluador = new();

    private sealed class EvaluadorFalso : IEstadoAtencionPorSucursal
    {
        public List<(Guid Restaurante, Guid Sucursal)> Llamadas { get; } = [];

        public HashSet<Guid> NoDisponibles { get; } = [];

        public Task<EstadoAtencionDetalle> CalcularAsync(Guid restauranteId, Guid sucursalId, CancellationToken ct)
        {
            Llamadas.Add((restauranteId, sucursalId));
            if (NoDisponibles.Contains(sucursalId))
            {
                throw new SucursalNoDisponibleException();
            }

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

    [Fact(DisplayName = "008/RF-01: una sucursal desactivada a mitad de la petición se omite del directorio")]
    public async Task Desactivada_a_mitad_de_la_peticion_se_omite()
    {
        var centro = SucursalesDePrueba.Crear(RestauranteId, "centro", "Centro", "C", "+525511111111");
        var norte = SucursalesDePrueba.Crear(RestauranteId, "norte", "Norte", "N", "+525522222222");
        _sucursales.Sucursales.AddRange([centro, norte]);
        _evaluador.NoDisponibles.Add(centro.Id);

        var lista = await ConsultarAsync();

        Assert.Equal(["Norte"], lista.Select(d => d.Nombre));
    }

    [Fact(DisplayName = "008/RF-01: sin sucursales activas devuelve lista vacía")]
    public async Task Sin_activas_vacia()
    {
        Assert.Empty(await ConsultarAsync());
    }

    /// <summary>Evalúa con el handler real de detalle, como lo hace la API, para fijar la regla del margen.</summary>
    private sealed class EvaluadorReal(SucursalRepositoryEnMemoria sucursales, RelojFijo reloj) : IEstadoAtencionPorSucursal
    {
        public Task<EstadoAtencionDetalle> CalcularAsync(Guid restauranteId, Guid sucursalId, CancellationToken ct)
        {
            var contexto = new ContextoSucursalFalso(sucursalId);
            return new ObtenerDetalleEstadoHandler(sucursales, new CierreTemporalRepositoryEnMemoria(contexto), contexto, reloj)
                .Handle(new ObtenerDetalleEstadoQuery(), ct);
        }
    }

    // La sucursal abre el martes 09:00-18:00 hora de Ciudad de México (UTC-6): cierra a las 00:00Z del miércoles 25.
    private static readonly DateTimeOffset HoraDeCierre = new(2026, 11, 25, 0, 0, 0, TimeSpan.Zero);

    private async Task<DirectorioSucursalDto> ConsultarConReglaRealAsync(DateTimeOffset ahora)
    {
        var sucursal = SucursalesDePrueba.Crear(RestauranteId, "centro", "Centro", "C", "+525511111111");
        _sucursales.Agregar(sucursal, Enum.GetValues<DiaSemana>().Select(d => d == DiaSemana.Martes
            ? HorarioDia.Crear(RestauranteId, sucursal.Id, d, new TimeOnly(9, 0), new TimeOnly(18, 0))
            : HorarioDia.Crear(RestauranteId, sucursal.Id, d, null, null)).ToList());
        var evaluador = new EvaluadorReal(_sucursales, new RelojFijo(ahora));

        var lista = await new ObtenerDirectorioHandler(_sucursales, new ContextoRestauranteFalso(RestauranteId), evaluador)
            .Handle(new ObtenerDirectorioQuery(), CancellationToken.None);
        return lista.Single();
    }

    [Fact(DisplayName = "015/RF-17: el directorio indica si la sucursal acepta pedidos (abierta)")]
    public async Task Acepta_pedidos_si_esta_abierta()
    {
        var d = await ConsultarConReglaRealAsync(HoraDeCierre.AddHours(-6));

        Assert.True(d.Abierta);
        Assert.True(d.AceptaPedidos);
    }

    [Fact(DisplayName = "015/RF-17: el directorio indica si la sucursal acepta pedidos (cerrada hace 10 minutos)")]
    public async Task Acepta_pedidos_dentro_del_margen()
    {
        var d = await ConsultarConReglaRealAsync(HoraDeCierre.AddMinutes(10));

        Assert.False(d.Abierta);
        Assert.True(d.AceptaPedidos);
    }

    [Fact(DisplayName = "015/RF-17: el directorio indica si la sucursal acepta pedidos (cerrada hace 2 horas)")]
    public async Task No_acepta_pedidos_fuera_del_margen()
    {
        var d = await ConsultarConReglaRealAsync(HoraDeCierre.AddHours(2));

        Assert.False(d.Abierta);
        Assert.False(d.AceptaPedidos);
    }
}
