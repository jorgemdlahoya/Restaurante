using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Tablero.Acciones;
using Restaurante.Application.Features.Tablero.Cancelacion;
using Restaurante.Application.Features.WhatsApp.Avisos;
using Restaurante.Application.Tests.Comun;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Tests.Features.Tablero;

public sealed class CancelarPedidoCajaTests
{
    private static readonly DateTimeOffset Creado = new(2026, 12, 8, 14, 0, 0, TimeSpan.FromHours(-6));
    private static readonly DateTimeOffset Ahora = new(2026, 12, 8, 15, 30, 0, TimeSpan.Zero);
    private const string TelefonoCliente = "+525512345678";
    private const string WhatsAppSucursal = "+525599990000";

    private readonly Guid _restauranteId = Guid.NewGuid();
    private readonly Guid _usuarioId = Guid.NewGuid();
    private readonly AlmacenPedidos _almacen = new();
    private readonly PedidoRepositoryEnMemoria _repo;
    private readonly NotificadorTableroEspia _notificador = new();
    private readonly SucursalRepositoryEnMemoria _sucursales;
    private readonly EnviadorWhatsAppPrueba _enviador = new();
    private readonly BajasAvisosEnMemoria _bajas = new();
    private readonly LoggerGrabador<CancelarPedidoCajaHandler> _log = new();
    private readonly Guid _sucursalId;
    private readonly CancelarPedidoCajaHandler _handler;

    public CancelarPedidoCajaTests()
    {
        _repo = new PedidoRepositoryEnMemoria(_almacen);
        _sucursales = new SucursalRepositoryEnMemoria(new ContextoRestauranteFalso(_restauranteId));
        var sucursal = SucursalesDePrueba.Crear(_restauranteId, "centro", "Centro", "CEN", WhatsAppSucursal);
        _sucursales.Sucursales.Add(sucursal);
        _sucursalId = sucursal.Id;

        var accion = new AccionTablero(_repo, _notificador, new LoggerGrabador<AccionTablero>());
        _handler = new CancelarPedidoCajaHandler(
            accion, new UsuarioActualFalso(_usuarioId), new TiempoFijo(Ahora), _sucursales, _enviador, _bajas, _log);
    }

    private Pedido Sembrar(EstadoPedido estado, int numero = 7)
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Tacos", "Orden", false, 130m, []);
        var pedido = Pedido.Crear(_restauranteId, _sucursalId, numero, new DateOnly(2026, 12, 8), CanalPedido.Web,
            "Ana López", TelefonoCliente, [new LineaValidada(variante, [], 1, 130m)], Guid.NewGuid(), Creado);
        typeof(Pedido).GetProperty(nameof(Pedido.Estado))!.SetValue(pedido, estado);
        _almacen.Pedidos.Add(pedido);
        return pedido;
    }

    private Task<CancelacionPedidoDto> Cancelar(Guid id, MotivoCancelacion motivo, string? detalle = null) =>
        _handler.Handle(new CancelarPedidoCajaCommand(id, motivo, detalle), CancellationToken.None);

    [Fact(DisplayName = "018/RF-06: el validador rechaza sin motivo, motivo fuera del enum, Otro vacío, Otro sólo espacios y Otro de 201 caracteres")]
    public void El_validador_rechaza_motivos_invalidos()
    {
        var validador = new CancelarPedidoCajaValidator();
        var id = Guid.NewGuid();

        Assert.False(validador.Validate(new CancelarPedidoCajaCommand(Guid.Empty, MotivoCancelacion.Duplicado, null)).IsValid);
        Assert.False(validador.Validate(new CancelarPedidoCajaCommand(id, null, null)).IsValid);
        Assert.False(validador.Validate(new CancelarPedidoCajaCommand(id, (MotivoCancelacion)99, null)).IsValid);
        Assert.False(validador.Validate(new CancelarPedidoCajaCommand(id, MotivoCancelacion.Otro, null)).IsValid);
        Assert.False(validador.Validate(new CancelarPedidoCajaCommand(id, MotivoCancelacion.Otro, "")).IsValid);
        Assert.False(validador.Validate(new CancelarPedidoCajaCommand(id, MotivoCancelacion.Otro, "   ")).IsValid);
        Assert.False(validador.Validate(new CancelarPedidoCajaCommand(id, MotivoCancelacion.Otro, new string('a', 201))).IsValid);
    }

    [Fact(DisplayName = "018/RF-06: el validador acepta cada motivo de lista y Otro de 200 caracteres con espacios a los lados")]
    public void El_validador_acepta_motivos_validos()
    {
        var validador = new CancelarPedidoCajaValidator();
        var id = Guid.NewGuid();

        foreach (var motivo in new[]
                 {
                     MotivoCancelacion.IngredienteAgotado, MotivoCancelacion.PedidoCliente,
                     MotivoCancelacion.Duplicado, MotivoCancelacion.SucursalNoAtiende,
                 })
        {
            Assert.True(validador.Validate(new CancelarPedidoCajaCommand(id, motivo, null)).IsValid);
            // Fuera de Otro, el detalle se ignora aunque sea largo.
            Assert.True(validador.Validate(new CancelarPedidoCajaCommand(id, motivo, new string('x', 300))).IsValid);
        }

        Assert.True(validador.Validate(
            new CancelarPedidoCajaCommand(id, MotivoCancelacion.Otro, "  " + new string('a', 200) + "  ")).IsValid);
    }

    [Fact(DisplayName = "018/RF-04: cancelar guarda Cancelada con el usuario actual, la hora y el texto del motivo y responde el DTO")]
    public async Task Cancelar_guarda_cancelada_con_usuario_hora_y_motivo()
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);
        pedido.MarcarPagado(Creado.AddMinutes(5));

        var dto = await Cancelar(pedido.Id, MotivoCancelacion.Duplicado);

        Assert.Equal(new CancelacionPedidoDto(pedido.Id, "Cancelada", true, true), dto);
        Assert.Equal(EstadoPedido.Cancelada, pedido.Estado);
        Assert.Equal(_usuarioId, pedido.CanceladoPorUsuarioId);
        Assert.Equal(Ahora, pedido.CanceladoEn);
        Assert.Equal("Pedido duplicado", pedido.MotivoCancelacion);
        Assert.Equal(1, _repo.Guardados);
    }

    [Fact(DisplayName = "018/RF-10: se envía Tu pedido #7 fue cancelado. Motivo: Se agotó un ingrediente. desde el WhatsApp de la sucursal al teléfono del cliente y AvisoEnviado es true")]
    public async Task Se_envia_el_whatsapp_de_cancelacion()
    {
        var pedido = Sembrar(EstadoPedido.Confirmada);

        var dto = await Cancelar(pedido.Id, MotivoCancelacion.IngredienteAgotado);

        Assert.True(dto.AvisoEnviado);
        var mensaje = Assert.Single(_enviador.Mensajes);
        Assert.Equal(
            (WhatsAppSucursal, TelefonoCliente, "Tu pedido #7 fue cancelado. Motivo: Se agotó un ingrediente."),
            mensaje);
        Assert.Empty(_log.Entradas);
    }

    [Fact(DisplayName = "031/RF-03: el aviso de cancelación es PedidoCancelado(número, motivo) con el origen de la sucursal")]
    public async Task Cancelar_envia_el_aviso_tipado()
    {
        var pedido = Sembrar(EstadoPedido.Confirmada);

        await Cancelar(pedido.Id, MotivoCancelacion.Otro, "  Se fue la luz  ");

        var (origen, telefono, aviso) = Assert.Single(_enviador.Avisos);
        Assert.Equal(new OrigenWhatsApp(_sucursalId, WhatsAppSucursal, null), origen);
        Assert.Equal(TelefonoCliente, telefono);
        Assert.Equal(new AvisoWhatsApp.PedidoCancelado(7, "Se fue la luz"), aviso);
    }

    [Fact(DisplayName = "031/RF-07: con baja de avisos, cancelar desde Caja no llama al enviador")]
    public async Task Con_baja_de_avisos_no_se_llama_al_enviador()
    {
        var pedido = Sembrar(EstadoPedido.Confirmada);
        await _bajas.DarDeBajaAsync(_restauranteId, _sucursalId, TelefonoCliente, Creado, CancellationToken.None);

        await Cancelar(pedido.Id, MotivoCancelacion.IngredienteAgotado);

        Assert.Empty(_enviador.Avisos);
    }

    [Fact(DisplayName = "023/RF-22: con baja activa, cancelar desde Caja no envía y responde AvisoEnviado = false")]
    public async Task Con_baja_activa_no_envia_y_responde_aviso_no_enviado()
    {
        var pedido = Sembrar(EstadoPedido.Confirmada);
        await _bajas.DarDeBajaAsync(_restauranteId, _sucursalId, TelefonoCliente, Creado, CancellationToken.None);

        var dto = await Cancelar(pedido.Id, MotivoCancelacion.IngredienteAgotado);

        Assert.False(dto.AvisoEnviado);
        Assert.Equal("Cancelada", dto.Estado);
        Assert.Equal(EstadoPedido.Cancelada, pedido.Estado);
        Assert.Empty(_enviador.Mensajes);
    }

    [Fact(DisplayName = "018/RF-10: con Otro el motivo del mensaje es el detalle recortado")]
    public async Task Con_otro_el_motivo_es_el_detalle_recortado()
    {
        var pedido = Sembrar(EstadoPedido.Confirmada, numero: 12);

        await Cancelar(pedido.Id, MotivoCancelacion.Otro, "  Se fue la luz  ");

        Assert.Equal("Se fue la luz", pedido.MotivoCancelacion);
        var mensaje = Assert.Single(_enviador.Mensajes);
        Assert.Equal("Tu pedido #12 fue cancelado. Motivo: Se fue la luz.", mensaje.Texto);
    }

    [Fact(DisplayName = "018/RF-10: con Otro cuyo detalle ya acaba en punto el mensaje no duplica el punto")]
    public async Task Con_otro_que_acaba_en_punto_no_duplica_el_punto()
    {
        var pedido = Sembrar(EstadoPedido.Confirmada, numero: 12);

        await Cancelar(pedido.Id, MotivoCancelacion.Otro, "Se fue la luz.");

        Assert.Equal("Se fue la luz.", pedido.MotivoCancelacion);
        var mensaje = Assert.Single(_enviador.Mensajes);
        Assert.Equal("Tu pedido #12 fue cancelado. Motivo: Se fue la luz.", mensaje.Texto);
    }

    [Theory(DisplayName = "018/RF-11: si el envío devuelve false o lanza, el pedido queda cancelado y AvisoEnviado es false")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Si_el_envio_falla_queda_cancelado_y_aviso_false(bool lanzar)
    {
        var pedido = Sembrar(EstadoPedido.Confirmada);
        _enviador.Fallar = !lanzar;
        _enviador.Lanzar = lanzar;

        var dto = await Cancelar(pedido.Id, MotivoCancelacion.SucursalNoAtiende);

        Assert.Equal(new CancelacionPedidoDto(pedido.Id, "Cancelada", false, false), dto);
        Assert.Equal(EstadoPedido.Cancelada, pedido.Estado);
        Assert.Equal(1, _repo.Guardados);
        var (nivel, mensaje, excepcion) = Assert.Single(_log.Entradas);
        Assert.Equal(LogLevel.Warning, nivel);
        Assert.Contains(pedido.Id.ToString(), mensaje);
        Assert.DoesNotContain(TelefonoCliente, mensaje);
        Assert.DoesNotContain(WhatsAppSucursal, mensaje);
        Assert.DoesNotContain("Tu pedido", mensaje);
        Assert.DoesNotContain("La sucursal no puede atenderlo", mensaje);
        Assert.DoesNotContain("Ana", mensaje);
        // La excepción lleva el texto en su mensaje: no se adjunta al log.
        Assert.Null(excepcion);
    }

    [Fact(DisplayName = "018/RF-09: tras cancelar se notifica Actualizado una vez con el id del pedido")]
    public async Task Tras_cancelar_se_notifica_actualizado_una_vez()
    {
        var pedido = Sembrar(EstadoPedido.Confirmada);

        await Cancelar(pedido.Id, MotivoCancelacion.PedidoCliente);

        var aviso = Assert.Single(_notificador.Avisos);
        Assert.Equal(
            new NotificadorTableroEspia.Aviso(pedido.RestauranteId, pedido.SucursalId, pedido.Id, TipoCambioTablero.Actualizado),
            aviso);
    }

    [Fact(DisplayName = "018/RF-05: cancelar un pedido Lista para entregar lanza TransicionInvalidaException y no envía nada")]
    public async Task Cancelar_lista_para_entrega_lanza_y_no_envia()
    {
        var pedido = Sembrar(EstadoPedido.ListaParaEntrega);

        await Assert.ThrowsAsync<TransicionInvalidaException>(() => Cancelar(pedido.Id, MotivoCancelacion.Duplicado));

        Assert.Equal(EstadoPedido.ListaParaEntrega, pedido.Estado);
        Assert.Equal(0, _repo.Guardados);
        Assert.Empty(_notificador.Avisos);
        Assert.Empty(_enviador.Mensajes);
    }

    [Fact(DisplayName = "018/RF-08: pedido inexistente lanza NoEncontradoException; dos conflictos seguidos lanzan ConflictoException")]
    public async Task Inexistente_lanza_no_encontrado_y_dos_conflictos_lanzan_conflicto()
    {
        var error404 = await Assert.ThrowsAsync<NoEncontradoException>(
            () => Cancelar(Guid.NewGuid(), MotivoCancelacion.Duplicado));
        Assert.Equal("Pedido no encontrado", error404.Message);

        var pedido = Sembrar(EstadoPedido.Confirmada);
        _repo.ChoquesPendientes = 2;
        var error409 = await Assert.ThrowsAsync<ConflictoException>(() => Cancelar(pedido.Id, MotivoCancelacion.Duplicado));

        Assert.Equal("El pedido cambió. Actualiza el tablero", error409.Message);
        Assert.Equal(EstadoPedido.Confirmada, pedido.Estado);
        Assert.Empty(_notificador.Avisos);
        Assert.Empty(_enviador.Mensajes);
    }

    [Fact(DisplayName = "018/RNF-05: si tras un conflicto el pedido ya está cancelado, se responde 400 y no se envía un segundo WhatsApp")]
    public async Task Tras_un_conflicto_con_pedido_ya_cancelado_responde_400_sin_whatsapp()
    {
        var pedido = Sembrar(EstadoPedido.Confirmada);
        _repo.ChoquesPendientes = 1;
        // Otro cajero canceló (y avisó al cliente) antes de que reintentemos.
        _repo.AlDescartar = () => pedido.CancelarEnCaja("Pedido duplicado", Guid.NewGuid(), Ahora.AddSeconds(-1));

        var error = await Assert.ThrowsAsync<TransicionInvalidaException>(
            () => Cancelar(pedido.Id, MotivoCancelacion.IngredienteAgotado));

        Assert.Contains("Cancelada a Cancelada", error.Message);
        Assert.Equal(0, _repo.Guardados);
        Assert.Empty(_notificador.Avisos);
        Assert.Empty(_enviador.Mensajes);
    }

    private sealed class TiempoFijo(DateTimeOffset ahora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => ahora;
    }
}
