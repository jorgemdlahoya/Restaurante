using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Pedidos;
using Restaurante.Application.Features.Pedidos.ConfirmarPedidoWeb;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Tests.Features.Pedidos;

/// <summary>Confirmación del pedido web con el código (016/HU-02).</summary>
public class ConfirmarPedidoWebTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero);
    private const string Codigo = "4821";

    private readonly Guid _restauranteId = Guid.NewGuid();
    private readonly Guid _sucursalId = Guid.NewGuid();
    private readonly RelojFijo _reloj = new(Ahora);
    private readonly AlmacenPedidos _almacen = new();
    private readonly PedidoRepositoryEnMemoria _pedidos;
    private readonly VerificacionPedidoRepositoryEnMemoria _verificaciones;
    private readonly Pedido _pedido;
    private readonly VerificacionPedido _verificacion;

    public ConfirmarPedidoWebTests()
    {
        _pedidos = new(_almacen);
        _verificaciones = new(_almacen, new ContextoRestauranteFalso(_restauranteId));
        _pedido = NuevoPedido();
        _almacen.Pedidos.Add(_pedido);
        _verificacion = VerificacionPedido.Crear(_restauranteId, _sucursalId, _pedido.Id, Codigo, Ahora, _pedido.LimiteConfirmacion);
        _almacen.Verificaciones.Add(_verificacion);
    }

    private Pedido NuevoPedido()
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Agua", "Regular", true, 30m, Array.Empty<GrupoOfrecido>());
        var linea = new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 1, 30m);
        return Pedido.Crear(_restauranteId, _sucursalId, 7, new DateOnly(2026, 11, 24), CanalPedido.Web,
            "José Ñúñez", "+525512345678", [linea], Guid.NewGuid(), Ahora);
    }

    private ConfirmarPedidoWebHandler Handler() => new(_pedidos, _verificaciones, _reloj,
        CreadorTrabajosImpresionDePrueba.SinImpresoras(_reloj), new AvisosPedidoConfirmado(
            new NotificadorTableroEspia(), new NotificadorImpresionEspia(),
            new Restaurante.Application.Tests.Comun.LoggerGrabador<AvisosPedidoConfirmado>()));

    private Task<PedidoConfirmadoDto> ConfirmarAsync(string codigo, Guid? pedidoId = null) =>
        Handler().Handle(new ConfirmarPedidoWebCommand(pedidoId ?? _pedido.Id, codigo), CancellationToken.None);

    private static void ForzarEstado(Pedido pedido, EstadoPedido estado) =>
        typeof(Pedido).GetProperty(nameof(Pedido.Estado))!.SetValue(pedido, estado);

    private static string Incorrecto(string codigo) => codigo == "0000" ? "1111" : "0000";

    [Fact(DisplayName = "016/RF-05: el código correcto confirma y repetirlo devuelve 200")]
    public async Task Codigo_correcto_confirma_y_es_idempotente()
    {
        var primera = await ConfirmarAsync(Codigo);

        Assert.Equal(new PedidoConfirmadoDto(7, "Confirmada"), primera);
        Assert.Equal(EstadoPedido.Confirmada, _pedido.Estado);
        Assert.Equal(1, _verificaciones.Guardados);

        var repetida = await ConfirmarAsync(Codigo);

        Assert.Equal(primera, repetida);
        Assert.Equal(EstadoPedido.Confirmada, _pedido.Estado);
        Assert.Equal(1, _verificaciones.Guardados);
        Assert.Equal(VerificacionPedido.Intentos, _verificacion.IntentosRestantes);
    }

    [Fact(DisplayName = "016/RF-07: tres incorrectos agotan el código y después responde Pide un código nuevo")]
    public async Task Tres_incorrectos_agotan_el_codigo()
    {
        var malo = Incorrecto(Codigo);

        var primero = await Assert.ThrowsAsync<CodigoIncorrectoException>(() => ConfirmarAsync(malo));
        Assert.Equal(("Código incorrecto. Te quedan 2 intentos", 2), (primero.Message, primero.IntentosRestantes));
        // El intento se guardó antes de responder 400.
        Assert.Equal(1, _verificaciones.Guardados);

        var segundo = await Assert.ThrowsAsync<CodigoIncorrectoException>(() => ConfirmarAsync(malo));
        Assert.Equal(("Código incorrecto. Te quedan 1 intentos", 1), (segundo.Message, segundo.IntentosRestantes));

        var tercero = await Assert.ThrowsAsync<CodigoIncorrectoException>(() => ConfirmarAsync(malo));
        Assert.Equal(("Código incorrecto. Pide un código nuevo", 0), (tercero.Message, tercero.IntentosRestantes));
        Assert.Equal(3, _verificaciones.Guardados);
        Assert.Equal(0, _verificacion.IntentosRestantes);

        // Con el código inválido, hasta el correcto responde 409 y no guarda nada.
        var despues = await Assert.ThrowsAsync<ConflictoException>(() => ConfirmarAsync(Codigo));
        Assert.Equal("Pide un código nuevo", despues.Message);
        Assert.Equal(3, _verificaciones.Guardados);
        Assert.Equal(EstadoPedido.PendienteConfirmacion, _pedido.Estado);
    }

    [Fact(DisplayName = "016/RF-08: código vencido no descuenta")]
    public async Task Codigo_vencido_no_descuenta()
    {
        _reloj.Ahora = Ahora.AddMinutes(10).AddTicks(1);

        var error = await Assert.ThrowsAsync<ConflictoException>(() => ConfirmarAsync(Incorrecto(Codigo)));

        Assert.Equal("Tu código venció. Pide uno nuevo", error.Message);
        Assert.Equal(VerificacionPedido.Intentos, _verificacion.IntentosRestantes);
        Assert.Equal(EstadoPedido.PendienteConfirmacion, _pedido.Estado);
        Assert.Equal(0, _verificaciones.Guardados);
    }

    [Fact(DisplayName = "016/RF-13: confirmar un pedido vencido lo expira y responde 409")]
    public async Task Pedido_vencido_se_expira()
    {
        _reloj.Ahora = Ahora.AddMinutes(15).AddTicks(1);

        var error = await Assert.ThrowsAsync<ConflictoException>(() => ConfirmarAsync(Codigo));

        Assert.Equal("Tu pedido expiró. Vuelve a hacerlo", error.Message);
        Assert.Equal(EstadoPedido.Expirada, _pedido.Estado);
        Assert.Equal(1, _verificaciones.Guardados);
    }

    [Fact(DisplayName = "016/RF-13: a los 15 minutos justos el pedido todavía se confirma")]
    public async Task En_el_limite_todavia_confirma()
    {
        // El código vence a los 10 minutos: se renueva a los 14 para llegar con código vigente al límite del pedido.
        _verificacion.Renovar(Codigo, Ahora.AddMinutes(14), _pedido.LimiteConfirmacion);
        _reloj.Ahora = Ahora.AddMinutes(15);

        var confirmado = await ConfirmarAsync(Codigo);

        Assert.Equal("Confirmada", confirmado.Estado);
    }

    [Fact(DisplayName = "016/RF-13: un pedido ya Expirada responde Tu pedido expiró sin guardar")]
    public async Task Pedido_expirado_responde_409()
    {
        _pedido.Expirar();

        var error = await Assert.ThrowsAsync<ConflictoException>(() => ConfirmarAsync(Codigo));

        Assert.Equal("Tu pedido expiró. Vuelve a hacerlo", error.Message);
        Assert.Equal(0, _verificaciones.Guardados);
    }

    [Theory(DisplayName = "016/RF-13: un pedido en otro estado responde Este pedido ya no se puede confirmar")]
    [InlineData(EstadoPedido.EnPreparacion)]
    [InlineData(EstadoPedido.ListaParaEntrega)]
    [InlineData(EstadoPedido.Entregada)]
    [InlineData(EstadoPedido.Cancelada)]
    public async Task Otro_estado_no_se_confirma(EstadoPedido estado)
    {
        ForzarEstado(_pedido, estado);

        var error = await Assert.ThrowsAsync<ConflictoException>(() => ConfirmarAsync(Codigo));

        Assert.Equal("Este pedido ya no se puede confirmar", error.Message);
        Assert.Equal(estado, _pedido.Estado);
    }

    [Fact(DisplayName = "016/RF-13: si la expiración gana la carrera responde Tu pedido expiró")]
    public async Task Si_la_expiracion_gana_responde_expiro()
    {
        // El proceso de expiración escribe antes que nosotros: nuestro guardado choca y al recargar se ve Expirada.
        _verificaciones.ChocarAlGuardar = true;
        _verificaciones.AlChocar = () => ForzarEstado(_pedido, EstadoPedido.Expirada);

        var error = await Assert.ThrowsAsync<ConflictoException>(() => ConfirmarAsync(Codigo));

        Assert.Equal("Tu pedido expiró. Vuelve a hacerlo", error.Message);
        Assert.Equal(EstadoPedido.Expirada, _pedido.Estado);
        Assert.Equal(1, _verificaciones.Recargas);
        Assert.Equal(0, _verificaciones.Guardados);
    }

    [Fact(DisplayName = "016/RNF-02: si otra confirmación gana la carrera responde 200")]
    public async Task Si_otra_confirmacion_gana_responde_200()
    {
        _verificaciones.ChocarAlGuardar = true;
        _verificaciones.AlChocar = () => ForzarEstado(_pedido, EstadoPedido.Confirmada);

        var confirmado = await ConfirmarAsync(Codigo);

        Assert.Equal(new PedidoConfirmadoDto(7, "Confirmada"), confirmado);
        Assert.Equal(1, _verificaciones.Recargas);
    }

    [Fact(DisplayName = "016/RNF-02: tras tres recargas con conflicto responde Inténtalo de nuevo")]
    public async Task Tras_tres_recargas_responde_intentalo_de_nuevo()
    {
        // Cada choque descarta lo hecho: al recargar el pedido sigue pendiente (otro proceso cambió otra cosa).
        _verificaciones.ChoquesPendientes = 4;
        _verificaciones.AlChocar = () => ForzarEstado(_pedido, EstadoPedido.PendienteConfirmacion);

        var error = await Assert.ThrowsAsync<ConflictoException>(() => ConfirmarAsync(Codigo));

        Assert.Equal("Inténtalo de nuevo", error.Message);
        Assert.Equal(3, _verificaciones.Recargas);
        Assert.Equal(4, _verificaciones.Choques);
    }

    [Fact(DisplayName = "016/RNF-02: un conflicto al guardar un incorrecto se repite y responde 400")]
    public async Task Conflicto_con_incorrecto_se_repite()
    {
        _verificaciones.ChocarAlGuardar = true;

        var error = await Assert.ThrowsAsync<CodigoIncorrectoException>(() => ConfirmarAsync(Incorrecto(Codigo)));

        Assert.Equal(1, _verificaciones.Recargas);
        Assert.Equal(1, _verificaciones.Guardados);
        Assert.StartsWith("Código incorrecto. Te quedan", error.Message);
    }

    [Fact(DisplayName = "016/RF-14: un pedido que no existe responde Pedido no encontrado")]
    public async Task Pedido_inexistente_responde_404()
    {
        var error = await Assert.ThrowsAsync<NoEncontradoException>(() => ConfirmarAsync(Codigo, Guid.NewGuid()));

        Assert.Equal("Pedido no encontrado", error.Message);
    }

    [Fact(DisplayName = "016/RF-07: un pedido sin verificación responde Pide un código nuevo")]
    public async Task Pedido_sin_verificacion_pide_codigo_nuevo()
    {
        _almacen.Verificaciones.Clear();

        var error = await Assert.ThrowsAsync<ConflictoException>(() => ConfirmarAsync(Codigo));

        Assert.Equal("Pide un código nuevo", error.Message);
        Assert.Equal(EstadoPedido.PendienteConfirmacion, _pedido.Estado);
    }

    [Theory(DisplayName = "016/RF-06: el validador rechaza un código que no es de 4 dígitos ASCII")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("123")]
    [InlineData("12345")]
    [InlineData("12a4")]
    [InlineData("١٢٣٤")]
    [InlineData(" 4821")]
    [InlineData("4821\n")]
    public void Validador_rechaza_formato(string? codigo)
    {
        var error = Assert.Single(new ValidadorConfirmarPedidoWeb().Validate(new ConfirmarPedidoWebCommand(_pedido.Id, codigo)).Errors);

        Assert.Equal(("Codigo", "El código debe tener 4 dígitos"), (error.PropertyName, error.ErrorMessage));
    }

    [Theory(DisplayName = "016/RF-06: el validador acepta 4 dígitos")]
    [InlineData("0000")]
    [InlineData("4821")]
    public void Validador_acepta_cuatro_digitos(string codigo) =>
        Assert.Empty(new ValidadorConfirmarPedidoWeb().Validate(new ConfirmarPedidoWebCommand(_pedido.Id, codigo)).Errors);
}
