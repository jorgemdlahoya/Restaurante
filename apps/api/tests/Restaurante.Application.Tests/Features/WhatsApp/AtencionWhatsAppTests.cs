using Restaurante.Application.Features.Sucursales.EstadoAtencion;
using Restaurante.Application.Features.WhatsApp.Bot;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Sucursales;

namespace Restaurante.Application.Tests.Features.WhatsApp;

/// <summary>Cerrado y margen de 30 minutos compartidos por el bot y el cierre del pedido (025/RF-14).</summary>
public class AtencionWhatsAppTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();

    // 2026-11-24 (martes) 18:00Z = 12:00 en Ciudad de México; abre martes 09:00-18:00 locales.
    private static readonly DateTimeOffset Abierta = new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero);

    // Cierra a las 18:00 locales = 00:00Z del miércoles.
    private static readonly DateTimeOffset HoraDeCierre = new(2026, 11, 25, 0, 0, 0, TimeSpan.Zero);

    private readonly SucursalRepositoryEnMemoria _sucursales = new(new ContextoRestauranteFalso(RestauranteId));
    private readonly Sucursal _sucursal;
    private readonly CierreTemporalRepositoryEnMemoria _cierres;

    public AtencionWhatsAppTests()
    {
        _sucursal = SucursalesDePrueba.Crear(RestauranteId, "centro", "Centro", "C", "+525511111111");
        _cierres = new(new ContextoSucursalFalso(_sucursal.Id));
    }

    private void ConHorarioDeMartes() =>
        _sucursales.Agregar(_sucursal, Enum.GetValues<DiaSemana>().Select(d => d == DiaSemana.Martes
            ? HorarioDia.Crear(RestauranteId, _sucursal.Id, d, new TimeOnly(9, 0), new TimeOnly(18, 0))
            : HorarioDia.Crear(RestauranteId, _sucursal.Id, d, null, null)).ToList());

    private AtencionWhatsApp Atencion() => new(_sucursales, _cierres);

    [Fact(DisplayName = "025/RF-14: AceptaPedidosAsync y MensajeCerradoAsync dan el margen de 30 min y el texto de la 023")]
    public async Task Margen_y_texto_de_cerrado()
    {
        ConHorarioDeMartes();
        var atencion = Atencion();
        var ct = CancellationToken.None;

        Assert.True(await atencion.AceptaPedidosAsync(_sucursal, Abierta, ct));
        Assert.Null(await atencion.MensajeCerradoAsync(_sucursal, Abierta, ct));

        // Cerrada hace 29 min: el bot ya responde cerrado, pero el pedido armado aún se acepta.
        var dentro = HoraDeCierre.AddMinutes(29);
        Assert.True(await atencion.AceptaPedidosAsync(_sucursal, dentro, ct));
        var mensaje = await atencion.MensajeCerradoAsync(_sucursal, dentro, ct);
        Assert.NotNull(mensaje);
        Assert.StartsWith("Estamos cerrados, abrimos ", mensaje);
        Assert.EndsWith(" a las 09:00.", mensaje);

        var fuera = HoraDeCierre.AddMinutes(31);
        Assert.False(await atencion.AceptaPedidosAsync(_sucursal, fuera, ct));
        Assert.Equal(mensaje, await atencion.MensajeCerradoAsync(_sucursal, fuera, ct));
    }

    [Fact(DisplayName = "025/RF-14: un cierre temporal vigente desde hace más de 30 min no acepta pedidos; uno de hace 10 min sí")]
    public async Task Cierre_temporal_con_margen()
    {
        ConHorarioDeMartes();
        _cierres.Cierres.Add(CierreTemporal.Crear(
            RestauranteId, _sucursal.Id, Abierta.AddMinutes(-10), Abierta.AddMinutes(60), null, Abierta.AddMinutes(-10)));

        Assert.True(await Atencion().AceptaPedidosAsync(_sucursal, Abierta, CancellationToken.None));
        Assert.NotNull(await Atencion().MensajeCerradoAsync(_sucursal, Abierta, CancellationToken.None));

        Assert.False(await Atencion().AceptaPedidosAsync(_sucursal, Abierta.AddMinutes(40), CancellationToken.None));
    }

    [Fact(DisplayName = "025/RF-14: sin horario el texto de cerrado es «Estamos cerrados por el momento.»")]
    public async Task Sin_horario()
    {
        _sucursales.Agregar(_sucursal, []);

        Assert.Equal(
            $"{CalculadoraEstadoAtencion.MensajeSinApertura}.",
            await Atencion().MensajeCerradoAsync(_sucursal, Abierta, CancellationToken.None));
        Assert.False(await Atencion().AceptaPedidosAsync(_sucursal, Abierta, CancellationToken.None));
    }
}
