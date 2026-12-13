using Microsoft.Extensions.Logging.Abstractions;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Impresion;
using Restaurante.Application.Features.Pedidos;
using Restaurante.Application.Features.Pedidos.ConfirmarPedidoWeb;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Impresion;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Tests.Features.Impresion;

/// <summary>Trabajos de impresión al confirmar el pedido (021/RF-10 a RF-12).</summary>
public class CreadorTrabajosImpresionTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 8, 14, 0, 0, TimeSpan.Zero);
    private const string Codigo = "4821";

    private readonly Guid _restauranteId = Guid.NewGuid();
    private readonly Guid _sucursalId = Guid.NewGuid();
    private readonly AlmacenPedidos _almacen = new();
    private readonly PedidoRepositoryEnMemoria _pedidos;
    private readonly VerificacionPedidoRepositoryEnMemoria _verificaciones;
    private readonly DispositivosImpresionEnMemoria _dispositivos;
    private readonly TrabajosImpresionEnMemoria _trabajos = new();
    private readonly Pedido _pedido;

    public CreadorTrabajosImpresionTests()
    {
        _pedidos = new(_almacen);
        _verificaciones = new(_almacen, new ContextoRestauranteFalso(_restauranteId));
        _dispositivos = new(new ContextoSucursalFalso(_sucursalId));
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Agua", "Regular", true, 30m, Array.Empty<GrupoOfrecido>());
        _pedido = Pedido.Crear(_restauranteId, _sucursalId, 7, new DateOnly(2026, 12, 8), CanalPedido.Web,
            "José Ñúñez", "+525512345678", [new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 1, 30m)],
            Guid.NewGuid(), Ahora);
        _almacen.Pedidos.Add(_pedido);
        _almacen.Verificaciones.Add(
            VerificacionPedido.Crear(_restauranteId, _sucursalId, _pedido.Id, Codigo, Ahora, _pedido.LimiteConfirmacion));
    }

    private void Impresora(string nombre, EstacionImpresion estaciones, bool baja = false)
    {
        var d = DispositivoImpresion.Crear(_restauranteId, _sucursalId, nombre, AnchoPapel.Mm80, estaciones, new string('a', 64), Ahora);
        if (baja)
        {
            d.DarDeBaja(Ahora);
        }

        _dispositivos.Agregar(d);
    }

    private CreadorTrabajosImpresion Creador() => new(_dispositivos, _trabajos, new RelojFijo(Ahora));

    private Task<PedidoConfirmadoDto> ConfirmarAsync() =>
        new ConfirmarPedidoWebHandler(_pedidos, _verificaciones, new RelojFijo(Ahora),
            Creador(), new AvisosPedidoConfirmado(
                new NotificadorTableroEspia(), new NotificadorImpresionEspia(), NullLogger<AvisosPedidoConfirmado>.Instance))
            .Handle(new ConfirmarPedidoWebCommand(_pedido.Id, Codigo), CancellationToken.None);

    [Fact(DisplayName = "021/RF-10: una impresora con ambas estaciones crea dos trabajos Pendiente con pedido, número y 0 intentos")]
    public async Task Ambas_estaciones_crean_dos_trabajos()
    {
        Impresora("Barra", EstacionImpresion.Mostrador | EstacionImpresion.Cocina);

        var creados = await Creador().AgregarAsync(_pedido, CancellationToken.None);

        Assert.Equal([EstacionImpresion.Mostrador, EstacionImpresion.Cocina], creados.Select(t => t.Estacion));
        Assert.Equal(creados, _trabajos.Trabajos);
        Assert.All(creados, t =>
        {
            Assert.Equal(EstadoTrabajoImpresion.Pendiente, t.Estado);
            Assert.Equal(_pedido.Id, t.PedidoId);
            Assert.Equal(7, t.NumeroOrden);
            Assert.Equal(0, t.Intentos);
        });
    }

    [Fact(DisplayName = "021/RF-10: dos impresoras de la misma estación crean un solo trabajo de esa estación")]
    public async Task Misma_estacion_un_solo_trabajo()
    {
        Impresora("A", EstacionImpresion.Cocina);
        Impresora("B", EstacionImpresion.Cocina);

        var creados = await Creador().AgregarAsync(_pedido, CancellationToken.None);

        Assert.Equal(EstacionImpresion.Cocina, Assert.Single(creados).Estacion);
        Assert.Single(_trabajos.Trabajos);
    }

    [Fact(DisplayName = "021/RF-11: una impresora sólo de Cocina crea un trabajo; sin impresoras activas (o sólo dadas de baja), ninguno")]
    public async Task Solo_cocina_y_sin_impresoras()
    {
        Impresora("Cocina", EstacionImpresion.Cocina);
        var creados = await Creador().AgregarAsync(_pedido, CancellationToken.None);
        Assert.Equal(EstacionImpresion.Cocina, Assert.Single(creados).Estacion);

        _dispositivos.Dispositivos.Clear();
        _trabajos.Trabajos.Clear();
        Assert.Empty(await Creador().AgregarAsync(_pedido, CancellationToken.None));

        Impresora("Baja", EstacionImpresion.Mostrador | EstacionImpresion.Cocina, baja: true);
        Assert.Empty(await Creador().AgregarAsync(_pedido, CancellationToken.None));
        Assert.Empty(_trabajos.Trabajos);
    }

    [Fact(DisplayName = "021/RF-10: confirmar con el código crea los trabajos en la confirmación")]
    public async Task Confirmar_crea_trabajos()
    {
        Impresora("Barra", EstacionImpresion.Mostrador | EstacionImpresion.Cocina);

        await ConfirmarAsync();

        Assert.Equal(2, _trabajos.Trabajos.Count);
    }

    [Fact(DisplayName = "021/RF-12: confirmar un pedido ya confirmado no crea trabajos")]
    public async Task Reconfirmar_no_crea_trabajos()
    {
        Impresora("Barra", EstacionImpresion.Mostrador | EstacionImpresion.Cocina);
        await ConfirmarAsync();
        _trabajos.Trabajos.Clear();

        var repetida = await ConfirmarAsync();

        Assert.Equal("Confirmada", repetida.Estado);
        Assert.Empty(_trabajos.Trabajos);
    }
}
