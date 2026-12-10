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
public sealed class ConsultasTableroTests : IDisposable
{
    private static readonly DateTimeOffset Creado = new(2026, 12, 8, 14, 0, 0, TimeSpan.FromHours(-6));

    private readonly FabricaApi _fabrica = new();
    private readonly RestauranteEntidad _restaurante;
    private readonly Sucursal _centro;
    private readonly Sucursal _norte;

    public ConsultasTableroTests()
    {
        _restaurante = _fabrica.SembrarRestaurante("La Esquina", "la-esquina");
        _centro = _fabrica.SembrarSucursal(_restaurante.Id, "centro", "Centro", "C");
        _norte = _fabrica.SembrarSucursal(_restaurante.Id, "norte", "Norte", "N");
    }

    public void Dispose() => _fabrica.Dispose();

    private Pedido Sembrar(
        RestauranteEntidad restaurante, Sucursal sucursal, int numero, EstadoPedido estado, DateTimeOffset creadoEn)
    {
        var grupo = new GrupoOfrecido(Guid.NewGuid(), "Salsa", 0, 2, []);
        var verde = new OpcionOfrecida(Guid.NewGuid(), "Salsa", "Verde", 0m);
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Quesadilla", "Grande", true, 90m, [grupo]);
        var pedido = Pedido.Crear(restaurante.Id, sucursal.Id, numero, DateOnly.FromDateTime(creadoEn.UtcDateTime),
            CanalPedido.Web, "Ana López", "+525512345678", [new LineaValidada(variante, [verde], 2, 90m)],
            Guid.NewGuid(), creadoEn);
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

    private static async Task<JsonElement> LeerAsync(HttpResponseMessage respuesta)
    {
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    [Fact(DisplayName = "017/RF-01: GET cocina devuelve el contrato con zonaHoraria")]
    public async Task Get_cocina_devuelve_el_contrato_con_zona_horaria()
    {
        var antiguo = Sembrar(_restaurante, _centro, 1, EstadoPedido.EnPreparacion, Creado.AddDays(-1));
        var nuevo = Sembrar(_restaurante, _centro, 2, EstadoPedido.Confirmada, Creado);
        Sembrar(_restaurante, _centro, 3, EstadoPedido.ListaParaEntrega, Creado);
        Sembrar(_restaurante, _norte, 4, EstadoPedido.Confirmada, Creado);

        var respuesta = await ClienteDe(Rol.Cocinero, _centro).GetAsync("/api/r/la-esquina/s/centro/tablero/cocina");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var texto = await respuesta.Content.ReadAsStringAsync();
        Assert.DoesNotContain("nombreCliente", texto);
        Assert.DoesNotContain("telefonoCliente", texto);
        Assert.DoesNotContain("total", texto);
        using var json = JsonDocument.Parse(texto);
        var raiz = json.RootElement;
        Assert.Equal("America/Mexico_City", raiz.GetProperty("zonaHoraria").GetString());
        var pedidos = raiz.GetProperty("pedidos");
        Assert.Equal(2, pedidos.GetArrayLength());
        Assert.Equal(antiguo.Id, pedidos[0].GetProperty("id").GetGuid());
        Assert.Equal(nuevo.Id, pedidos[1].GetProperty("id").GetGuid());
        Assert.Equal(2, pedidos[1].GetProperty("numero").GetInt32());
        Assert.Equal("Web", pedidos[1].GetProperty("canal").GetString());
        Assert.Equal("Confirmada", pedidos[1].GetProperty("estado").GetString());
        Assert.Equal(nuevo.CreadoEn, pedidos[1].GetProperty("creadoEn").GetDateTimeOffset());
        var linea = pedidos[1].GetProperty("lineas")[0];
        Assert.Equal(2, linea.GetProperty("cantidad").GetInt32());
        Assert.Equal("Quesadilla", linea.GetProperty("nombrePlatillo").GetString());
        Assert.Equal("Grande", linea.GetProperty("nombreVariante").GetString());
        var opcion = linea.GetProperty("opciones")[0];
        Assert.Equal("Salsa", opcion.GetProperty("nombreGrupo").GetString());
        Assert.Equal("Verde", opcion.GetProperty("nombreOpcion").GetString());
    }

    [Fact(DisplayName = "017/RF-10: GET caja devuelve el contrato")]
    public async Task Get_caja_devuelve_el_contrato()
    {
        var pedido = Sembrar(_restaurante, _centro, 1, EstadoPedido.ListaParaEntrega, Creado);
        pedido.MarcarPagado(Creado.AddMinutes(20));
        Sembrar(_restaurante, _centro, 2, EstadoPedido.Entregada, Creado);

        var respuesta = await ClienteDe(Rol.Cajero, _centro).GetAsync("/api/r/la-esquina/s/centro/tablero/caja");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var texto = await respuesta.Content.ReadAsStringAsync();
        Assert.DoesNotContain("lineas", texto);
        using var json = JsonDocument.Parse(texto);
        var raiz = json.RootElement;
        Assert.Equal("America/Mexico_City", raiz.GetProperty("zonaHoraria").GetString());
        var fila = Assert.Single(raiz.GetProperty("pedidos").EnumerateArray());
        Assert.Equal(pedido.Id, fila.GetProperty("id").GetGuid());
        Assert.Equal(1, fila.GetProperty("numero").GetInt32());
        Assert.Equal("Web", fila.GetProperty("canal").GetString());
        Assert.Equal("ListaParaEntrega", fila.GetProperty("estado").GetString());
        Assert.Equal("Ana López", fila.GetProperty("nombreCliente").GetString());
        Assert.Equal("+525512345678", fila.GetProperty("telefonoCliente").GetString());
        Assert.Equal(180m, fila.GetProperty("total").GetDecimal());
        Assert.True(fila.GetProperty("pagado").GetBoolean());
        Assert.Equal(pedido.PagadoEn, fila.GetProperty("pagadoEn").GetDateTimeOffset());
    }

    [Theory(DisplayName = "017/RF-02: cocina admite cocinero y administradores; cajero 403; sin token 401")]
    [InlineData(Rol.Cocinero, HttpStatusCode.OK)]
    [InlineData(Rol.AdministradorSucursal, HttpStatusCode.OK)]
    [InlineData(Rol.AdministradorGeneral, HttpStatusCode.OK)]
    [InlineData(Rol.Cajero, HttpStatusCode.Forbidden)]
    public async Task Cocina_segun_rol(Rol rol, HttpStatusCode esperado)
    {
        var respuesta = await ClienteDe(rol, _centro).GetAsync("/api/r/la-esquina/s/centro/tablero/cocina");

        Assert.Equal(esperado, respuesta.StatusCode);
    }

    [Fact(DisplayName = "017/RF-02: cocina sin token responde 401")]
    public async Task Cocina_sin_token_responde_401()
    {
        var respuesta = await _fabrica.CreateClient().GetAsync("/api/r/la-esquina/s/centro/tablero/cocina");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Theory(DisplayName = "017/RF-11: caja admite cajero y administradores; cocinero 403; sin token 401")]
    [InlineData(Rol.Cajero, HttpStatusCode.OK)]
    [InlineData(Rol.AdministradorSucursal, HttpStatusCode.OK)]
    [InlineData(Rol.AdministradorGeneral, HttpStatusCode.OK)]
    [InlineData(Rol.Cocinero, HttpStatusCode.Forbidden)]
    public async Task Caja_segun_rol(Rol rol, HttpStatusCode esperado)
    {
        var respuesta = await ClienteDe(rol, _centro).GetAsync("/api/r/la-esquina/s/centro/tablero/caja");

        Assert.Equal(esperado, respuesta.StatusCode);
    }

    [Fact(DisplayName = "017/RF-11: caja sin token responde 401")]
    public async Task Caja_sin_token_responde_401()
    {
        var respuesta = await _fabrica.CreateClient().GetAsync("/api/r/la-esquina/s/centro/tablero/caja");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Theory(DisplayName = "017/RF-03: restaurante A no ve el tablero de B y una sucursal no asignada responde 404")]
    [InlineData("cocina", Rol.Cocinero)]
    [InlineData("caja", Rol.Cajero)]
    public async Task Aislamiento_por_restaurante_y_sucursal(string tablero, Rol rol)
    {
        var otro = _fabrica.SembrarRestaurante("Otro", "otro");
        var ajena = _fabrica.SembrarSucursal(otro.Id, "ajena", "Ajena", "A");
        Sembrar(otro, ajena, 1, EstadoPedido.Confirmada, Creado);
        Sembrar(_restaurante, _norte, 2, EstadoPedido.Confirmada, Creado);

        var deOtroRestaurante = await ClienteDe(rol, _centro).GetAsync($"/api/r/otro/s/ajena/tablero/{tablero}");
        var sinAsignar = await ClienteDe(rol, _centro).GetAsync($"/api/r/la-esquina/s/norte/tablero/{tablero}");
        var propia = await LeerAsync(await ClienteDe(rol, _centro).GetAsync($"/api/r/la-esquina/s/centro/tablero/{tablero}"));

        Assert.True(deOtroRestaurante.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden);
        Assert.Equal(HttpStatusCode.NotFound, sinAsignar.StatusCode);
        Assert.Equal(0, propia.GetProperty("pedidos").GetArrayLength());
    }
}
