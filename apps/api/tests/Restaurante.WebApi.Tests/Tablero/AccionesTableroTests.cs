using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Tests.Infraestructura;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.WebApi.Tests.Tablero;

[Collection(ColeccionApi.Nombre)]
public sealed class AccionesTableroTests : IDisposable
{
    private static readonly DateTimeOffset Creado = new(2026, 12, 8, 14, 0, 0, TimeSpan.FromHours(-6));

    private readonly FabricaApi _fabrica = new();
    private readonly RestauranteEntidad _restaurante;
    private readonly Sucursal _centro;
    private readonly Sucursal _norte;

    public AccionesTableroTests()
    {
        _restaurante = _fabrica.SembrarRestaurante("La Esquina", "la-esquina");
        _centro = _fabrica.SembrarSucursal(_restaurante.Id, "centro", "Centro", "C");
        _norte = _fabrica.SembrarSucursal(_restaurante.Id, "norte", "Norte", "N");
    }

    public void Dispose() => _fabrica.Dispose();

    private Pedido Sembrar(
        RestauranteEntidad restaurante, Sucursal sucursal, EstadoPedido estado, bool pagado = false)
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Tacos", "Orden", false, 130m, []);
        var pedido = Pedido.Crear(restaurante.Id, sucursal.Id, 1, DateOnly.FromDateTime(Creado.UtcDateTime),
            CanalPedido.Web, "Ana López", "+525512345678", [new LineaValidada(variante, [], 1, 130m)],
            Guid.NewGuid(), Creado);
        if (pagado)
        {
            pedido.Confirmar();
            pedido.MarcarPagado(Creado.AddMinutes(5));
        }

        typeof(Pedido).GetProperty(nameof(Pedido.Estado))!.SetValue(pedido, estado);

        _fabrica.Pedidos.Pedidos.Add(pedido);
        return pedido;
    }

    private HttpClient ClienteDe(Rol rol, params Sucursal[] sucursales) => ClienteDe(_restaurante, rol, sucursales);

    private HttpClient ClienteDe(RestauranteEntidad restaurante, Rol rol, params Sucursal[] sucursales)
    {
        var usuario = Usuario.Crear(
            restaurante.Id, $"u-{Guid.NewGuid():N}", "sin-hash", rol,
            Usuario.CardinalidadValida(rol, 0) ? [] : sucursales.Select(s => s.Id).ToList(), DateTimeOffset.UtcNow);
        _fabrica.Usuarios.Agregar(usuario);
        var cliente = _fabrica.CreateClient();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", _fabrica.EmitirToken(rol, usuarioId: usuario.Id, restauranteId: restaurante.Id));
        return cliente;
    }

    private static string Ruta(string slug, string sucursal, Guid id, string accion) =>
        $"/api/r/{slug}/s/{sucursal}/tablero/pedidos/{id}/{accion}";

    private static async Task<JsonElement> LeerAsync(HttpResponseMessage respuesta)
    {
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    private static async Task AfirmarProblemaAsync(
        HttpResponseMessage respuesta, HttpStatusCode estado, string titulo, string detalle)
    {
        Assert.Equal(estado, respuesta.StatusCode);
        var json = await LeerAsync(respuesta);
        Assert.Equal(titulo, json.GetProperty("title").GetString());
        Assert.Equal(detalle, json.GetProperty("detail").GetString());
    }

    [Fact(DisplayName = "017/RF-06: POST preparación pasa Nuevo a En preparación y responde el contrato")]
    public async Task Preparacion_responde_el_contrato()
    {
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.Confirmada);

        var respuesta = await ClienteDe(Rol.Cocinero, _centro)
            .PostAsync(Ruta("la-esquina", "centro", pedido.Id, "preparacion"), null);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var json = await LeerAsync(respuesta);
        Assert.Equal(pedido.Id, json.GetProperty("id").GetGuid());
        Assert.Equal("EnPreparacion", json.GetProperty("estado").GetString());
        Assert.False(json.GetProperty("pagado").GetBoolean());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("pagadoEn").ValueKind);
    }

    [Fact(DisplayName = "017/RF-07: POST lista pasa a Lista para entregar y no envía nada al cliente")]
    public async Task Lista_no_envia_nada_al_cliente()
    {
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.EnPreparacion);

        var respuesta = await ClienteDe(Rol.Cocinero, _centro)
            .PostAsync(Ruta("la-esquina", "centro", pedido.Id, "lista"), null);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("ListaParaEntrega", (await LeerAsync(respuesta)).GetProperty("estado").GetString());
        Assert.Empty(_fabrica.WhatsApp.Mensajes);
    }

    [Fact(DisplayName = "017/RF-13: POST pago fija pagado y pagadoEn y repetirlo conserva la hora")]
    public async Task Pago_fija_pagado_y_repetirlo_conserva_la_hora()
    {
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.EnPreparacion);
        var cliente = ClienteDe(Rol.Cajero, _centro);

        var primero = await LeerAsync(await cliente.PostAsync(Ruta("la-esquina", "centro", pedido.Id, "pago"), null));
        await Task.Delay(20);
        var segundo = await LeerAsync(await cliente.PostAsync(Ruta("la-esquina", "centro", pedido.Id, "pago"), null));

        Assert.True(primero.GetProperty("pagado").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, primero.GetProperty("pagadoEn").ValueKind);
        Assert.Equal(primero.GetProperty("pagadoEn").GetDateTimeOffset(), segundo.GetProperty("pagadoEn").GetDateTimeOffset());
    }

    [Fact(DisplayName = "017/RF-14: POST entrega de un pedido pagado y lista responde Entregada")]
    public async Task Entrega_responde_entregada()
    {
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.ListaParaEntrega, pagado: true);

        var respuesta = await ClienteDe(Rol.Cajero, _centro)
            .PostAsync(Ruta("la-esquina", "centro", pedido.Id, "entrega"), null);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("Entregada", (await LeerAsync(respuesta)).GetProperty("estado").GetString());
    }

    [Fact(DisplayName = "017/RF-08: 400 con el mensaje exacto al marcar lista un pedido Nuevo")]
    public async Task Marcar_lista_un_pedido_nuevo_responde_400()
    {
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.Confirmada);

        var respuesta = await ClienteDe(Rol.Cocinero, _centro)
            .PostAsync(Ruta("la-esquina", "centro", pedido.Id, "lista"), null);

        await AfirmarProblemaAsync(
            respuesta, HttpStatusCode.BadRequest, "Solicitud inválida", "El pedido no se puede pasar de Nuevo a Lista para entregar");
    }

    [Fact(DisplayName = "017/RF-15: 400 Cobra el pedido antes de entregarlo")]
    public async Task Entregar_sin_pagar_responde_400()
    {
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.ListaParaEntrega);

        var respuesta = await ClienteDe(Rol.Cajero, _centro)
            .PostAsync(Ruta("la-esquina", "centro", pedido.Id, "entrega"), null);

        await AfirmarProblemaAsync(
            respuesta, HttpStatusCode.BadRequest, "Solicitud inválida", "Cobra el pedido antes de entregarlo");
    }

    [Fact(DisplayName = "017/RF-13: 400 Este pedido ya no se puede cobrar en un pedido entregado")]
    public async Task Cobrar_un_pedido_entregado_responde_400()
    {
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.Entregada, pagado: true);

        var respuesta = await ClienteDe(Rol.Cajero, _centro)
            .PostAsync(Ruta("la-esquina", "centro", pedido.Id, "pago"), null);

        await AfirmarProblemaAsync(
            respuesta, HttpStatusCode.BadRequest, "Solicitud inválida", "Este pedido ya no se puede cobrar");
    }

    [Theory(DisplayName = "017/RF-02: cajero no puede iniciar preparación (403)")]
    [InlineData("preparacion")]
    [InlineData("lista")]
    public async Task Cajero_no_puede_las_acciones_de_cocina(string accion)
    {
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.Confirmada);

        var respuesta = await ClienteDe(Rol.Cajero, _centro)
            .PostAsync(Ruta("la-esquina", "centro", pedido.Id, accion), null);

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.Equal(EstadoPedido.Confirmada, pedido.Estado);
    }

    [Theory(DisplayName = "017/RF-11: cocinero no puede cobrar ni entregar (403)")]
    [InlineData("pago")]
    [InlineData("entrega")]
    public async Task Cocinero_no_puede_las_acciones_de_caja(string accion)
    {
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.ListaParaEntrega);

        var respuesta = await ClienteDe(Rol.Cocinero, _centro)
            .PostAsync(Ruta("la-esquina", "centro", pedido.Id, accion), null);

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.False(pedido.Pagado);
        Assert.Equal(EstadoPedido.ListaParaEntrega, pedido.Estado);
    }

    [Theory(DisplayName = "017/RF-02: sin token las acciones responden 401")]
    [InlineData("preparacion")]
    [InlineData("pago")]
    public async Task Sin_token_responde_401(string accion)
    {
        var pedido = Sembrar(_restaurante, _centro, EstadoPedido.Confirmada);

        var respuesta = await _fabrica.CreateClient()
            .PostAsync(Ruta("la-esquina", "centro", pedido.Id, accion), null);

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Theory(DisplayName = "017/RF-03: acciones sobre un pedido de otra sucursal o restaurante responden 404")]
    [InlineData("preparacion", Rol.Cocinero)]
    [InlineData("lista", Rol.Cocinero)]
    [InlineData("pago", Rol.Cajero)]
    [InlineData("entrega", Rol.Cajero)]
    public async Task Pedido_de_otra_sucursal_o_restaurante_responde_404(string accion, Rol rol)
    {
        var otro = _fabrica.SembrarRestaurante("Otro", "otro");
        var ajena = _fabrica.SembrarSucursal(otro.Id, "ajena", "Ajena", "A");
        var deOtroRestaurante = Sembrar(otro, ajena, EstadoPedido.ListaParaEntrega, pagado: true);
        var deNorte = Sembrar(_restaurante, _norte, EstadoPedido.ListaParaEntrega, pagado: true);
        var cliente = ClienteDe(rol, _centro, _norte);

        // El cliente asignado a la sucursal centro usa la ruta de centro con un pedido de norte (u otro restaurante).
        var enOtraSucursal = await cliente.PostAsync(Ruta("la-esquina", "centro", deNorte.Id, accion), null);
        var enOtroRestaurante = await cliente.PostAsync(Ruta("la-esquina", "centro", deOtroRestaurante.Id, accion), null);
        var rutaAjena = await cliente.PostAsync(Ruta("otro", "ajena", deOtroRestaurante.Id, accion), null);

        Assert.Equal(HttpStatusCode.NotFound, enOtraSucursal.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, enOtroRestaurante.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, rutaAjena.StatusCode);
        Assert.Equal(EstadoPedido.ListaParaEntrega, deNorte.Estado);
        Assert.Equal(EstadoPedido.ListaParaEntrega, deOtroRestaurante.Estado);
    }

    [Fact(DisplayName = "017/RF-03: un id inexistente responde 404")]
    public async Task Id_inexistente_responde_404()
    {
        var respuesta = await ClienteDe(Rol.Cocinero, _centro)
            .PostAsync(Ruta("la-esquina", "centro", Guid.NewGuid(), "lista"), null);

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }
}
