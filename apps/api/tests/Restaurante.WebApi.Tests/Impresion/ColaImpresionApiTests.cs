using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Impresion;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.Usuarios;
using Restaurante.WebApi.Tests.Infraestructura;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.WebApi.Tests.Impresion;

/// <summary>Cola del teléfono autenticada con el código de vinculación (021/RF-13 a RF-18, RNF-02).</summary>
[Collection(ColeccionApi.Nombre)]
public sealed class ColaImpresionApiTests : IDisposable
{
    private const string Cabecera = "X-Codigo-Dispositivo";
    private const string Trabajos = "/api/r/resto-a/s/centro/impresion/trabajos";
    private static readonly DateTimeOffset Ahora = new(2026, 12, 10, 13, 0, 0, TimeSpan.Zero);

    private readonly CapturaLogs _logs = new();
    private readonly FabricaApi _fabrica;
    private readonly RestauranteEntidad _a;
    private readonly RestauranteEntidad _b;
    private readonly Sucursal _centro;
    private readonly Sucursal _norte;
    private readonly Sucursal _centroB;

    public ColaImpresionApiTests()
    {
        _fabrica = new FabricaApi
        {
            AjustarServicios = servicios =>
            {
                servicios.RemoveAll<IReloj>();
                servicios.AddSingleton<IReloj>(new RelojFijo(Ahora));
                servicios.AddSingleton<ILoggerProvider>(_logs);
                servicios.Configure<LoggerFilterOptions>(o =>
                    o.Rules.Add(new LoggerFilterRule(typeof(CapturaLogs).FullName, null, LogLevel.Trace, null)));
            },
        };
        _a = _fabrica.SembrarRestaurante("Resto A", "resto-a");
        _b = _fabrica.SembrarRestaurante("Resto B", "resto-b");
        _centro = _fabrica.SembrarSucursal(_a.Id, "centro", "Centro", "C");
        _norte = _fabrica.SembrarSucursal(_a.Id, "norte", "Norte", "N");
        _centroB = _fabrica.SembrarSucursal(_b.Id, "centro", "Centro B", "B");
    }

    public void Dispose() => _fabrica.Dispose();

    private HttpClient Admin(RestauranteEntidad? restaurante = null)
    {
        var propio = restaurante ?? _a;
        var usuario = Usuario.Crear(propio.Id, $"u-{Guid.NewGuid():N}", "sin-hash", Rol.AdministradorGeneral, [],
            DateTimeOffset.UtcNow);
        _fabrica.Usuarios.Agregar(usuario);
        var cliente = _fabrica.CreateClient();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", _fabrica.EmitirToken(Rol.AdministradorGeneral, usuarioId: usuario.Id, restauranteId: propio.Id));
        return cliente;
    }

    private HttpClient Telefono(string? codigo)
    {
        var cliente = _fabrica.CreateClient();
        if (codigo is not null)
        {
            cliente.DefaultRequestHeaders.Add(Cabecera, codigo);
        }

        return cliente;
    }

    private static async Task<JsonElement> LeerAsync(HttpResponseMessage respuesta)
    {
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    /// <summary>Registra una impresora por el endpoint de administración y devuelve su id y su código.</summary>
    private async Task<(Guid Id, string Codigo)> ImpresoraAsync(
        string estaciones = "\"Cocina\"", string slug = "resto-a", string sucursal = "centro",
        RestauranteEntidad? restaurante = null, int ancho = 58)
    {
        var respuesta = await Admin(restaurante).PostAsync(
            $"/api/r/{slug}/s/{sucursal}/impresoras",
            new StringContent($$"""{ "nombre": "Barra {{Guid.NewGuid():N}}", "ancho": {{ancho}}, "estaciones": [{{estaciones}}] }""",
                Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var json = await LeerAsync(respuesta);
        return (json.GetProperty("id").GetGuid(), json.GetProperty("codigoVinculacion").GetString()!);
    }

    private TrabajoImpresion Trabajo(
        EstacionImpresion estacion = EstacionImpresion.Cocina, Sucursal? sucursal = null, int numero = 1,
        DateTimeOffset? creadoEn = null)
    {
        var destino = sucursal ?? _centro;
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Agua", "Regular", true, 30m, Array.Empty<GrupoOfrecido>());
        var pedido = Pedido.Crear(destino.RestauranteId, destino.Id, numero, new DateOnly(2026, 12, 10), CanalPedido.Web,
            "José Ñúñez", "+525512345678", [new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 1, 30m)],
            Guid.NewGuid(), creadoEn ?? Ahora.AddMinutes(-1));
        _fabrica.Pedidos.Pedidos.Add(pedido);
        var trabajo = TrabajoImpresion.Crear(pedido, estacion, creadoEn ?? Ahora.AddMinutes(-1));
        _fabrica.Impresion.Trabajos.Add(trabajo);
        return trabajo;
    }

    /// <summary>Cancela el pedido del trabajo (el cliente cancela antes de confirmar).</summary>
    private void CancelarPedido(TrabajoImpresion trabajo) =>
        _fabrica.Pedidos.Pedidos.Single(p => p.Id == trabajo.PedidoId).CancelarPorCliente(Ahora);

    private static byte[] Ticket(JsonElement json) => Convert.FromBase64String(json.GetProperty("ticket").GetString()!);

    private static async Task AssertNoAutorizadoAsync(HttpResponseMessage respuesta)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        var json = await LeerAsync(respuesta);
        Assert.Equal(401, json.GetProperty("status").GetInt32());
        Assert.Equal("Dispositivo no autorizado", json.GetProperty("title").GetString());
    }

    private static async Task AssertConflictoAsync(HttpResponseMessage respuesta, string mensaje)
    {
        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        var json = await LeerAsync(respuesta);
        Assert.Equal("Conflicto", json.GetProperty("title").GetString());
        Assert.Equal(mensaje, json.GetProperty("detail").GetString());
    }

    [Theory(DisplayName = "021/RF-13: sin cabecera, con un código desconocido, con el código anterior a regenerar, de una impresora dada de baja o de otra sucursal → 401 \"Dispositivo no autorizado\"")]
    [InlineData("sin cabecera")]
    [InlineData("desconocido")]
    [InlineData("anterior a regenerar")]
    [InlineData("dada de baja")]
    [InlineData("otra sucursal")]
    [InlineData("otro restaurante")]
    public async Task Codigo_invalido_da_401(string caso)
    {
        var trabajo = Trabajo();
        string? codigo;
        switch (caso)
        {
            case "sin cabecera":
                codigo = null;
                break;
            case "desconocido":
                codigo = new string('x', 43);
                break;
            case "anterior a regenerar":
            {
                var (id, anterior) = await ImpresoraAsync();
                var regenerar = await Admin().PostAsync($"/api/r/resto-a/s/centro/impresoras/{id}/codigo", null);
                Assert.Equal(HttpStatusCode.OK, regenerar.StatusCode);
                codigo = anterior;
                break;
            }

            case "dada de baja":
            {
                var (id, vigente) = await ImpresoraAsync();
                var baja = await Admin().DeleteAsync($"/api/r/resto-a/s/centro/impresoras/{id}");
                Assert.Equal(HttpStatusCode.NoContent, baja.StatusCode);
                codigo = vigente;
                break;
            }

            case "otra sucursal":
                codigo = (await ImpresoraAsync(sucursal: "norte")).Codigo;
                break;
            default:
                codigo = (await ImpresoraAsync(slug: "resto-b", restaurante: _b)).Codigo;
                break;
        }

        var telefono = Telefono(codigo);

        await AssertNoAutorizadoAsync(await telefono.GetAsync(Trabajos));
        await AssertNoAutorizadoAsync(await telefono.PostAsync($"{Trabajos}/{trabajo.Id}/reclamo", null));
        await AssertNoAutorizadoAsync(await telefono.PostAsync(
            $"{Trabajos}/{trabajo.Id}/resultado", new StringContent("""{ "impreso": true }""", Encoding.UTF8, "application/json")));
        Assert.Equal(EstadoTrabajoImpresion.Pendiente, trabajo.Estado);
    }

    [Fact(DisplayName = "021/RF-13: un JWT de administrador sin código → 401; el código no abre …/impresoras ni …/tablero/caja (401)")]
    public async Task Jwt_no_sirve_y_el_codigo_no_abre_otros_endpoints()
    {
        var (_, codigo) = await ImpresoraAsync();

        await AssertNoAutorizadoAsync(await Admin().GetAsync(Trabajos));

        var telefono = Telefono(codigo);
        var impresoras = await telefono.GetAsync("/api/r/resto-a/s/centro/impresoras");
        var caja = await telefono.GetAsync("/api/r/resto-a/s/centro/tablero/caja");
        Assert.Equal(HttpStatusCode.Unauthorized, impresoras.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, caja.StatusCode);
        Assert.Equal("No autenticado", (await LeerAsync(impresoras)).GetProperty("title").GetString());
    }

    [Fact(DisplayName = "021/RF-14: GET con el código responde 200 con TrabajoImpresionDto")]
    public async Task Get_lista_los_trabajos_disponibles()
    {
        var (_, codigo) = await ImpresoraAsync();
        var segundo = Trabajo(numero: 8, creadoEn: Ahora.AddMinutes(-1));
        var primero = Trabajo(numero: 7, creadoEn: Ahora.AddMinutes(-5));
        Trabajo(EstacionImpresion.Mostrador, numero: 9);
        Trabajo(sucursal: _norte, numero: 10);
        Trabajo(sucursal: _centroB, numero: 11);

        var respuesta = await Telefono(codigo).GetAsync(Trabajos);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var lista = (await LeerAsync(respuesta)).EnumerateArray().ToList();
        Assert.Equal([primero.Id, segundo.Id], lista.Select(t => t.GetProperty("id").GetGuid()));
        var json = lista[0];
        Assert.Equal(
            ["estacion", "estado", "id", "intentos", "numeroOrden", "pedidoId"],
            json.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(primero.PedidoId, json.GetProperty("pedidoId").GetGuid());
        Assert.Equal(7, json.GetProperty("numeroOrden").GetInt32());
        Assert.Equal("Cocina", json.GetProperty("estacion").GetString());
        Assert.Equal("Pendiente", json.GetProperty("estado").GetString());
        Assert.Equal(0, json.GetProperty("intentos").GetInt32());
    }

    [Fact(DisplayName = "021/RF-15: reclamo 200 y repetido 200")]
    public async Task Reclamo_y_repetido()
    {
        var (id, codigo) = await ImpresoraAsync();
        var trabajo = Trabajo();
        var telefono = Telefono(codigo);

        var primero = await telefono.PostAsync($"{Trabajos}/{trabajo.Id}/reclamo", null);
        var repetido = await telefono.PostAsync($"{Trabajos}/{trabajo.Id}/reclamo", null);

        Assert.Equal(HttpStatusCode.OK, primero.StatusCode);
        Assert.Equal(HttpStatusCode.OK, repetido.StatusCode);
        var json = await LeerAsync(primero);
        Assert.Equal("Enviado", json.GetProperty("estado").GetString());
        Assert.Equal(1, json.GetProperty("intentos").GetInt32());
        Assert.Equal(json.ToString(), (await LeerAsync(repetido)).ToString());
        Assert.Equal(id, trabajo.DispositivoId);
        Assert.Equal(Ahora, trabajo.ReclamadoEn);
    }

    [Fact(DisplayName = "021/RF-16: reclamo de otro dispositivo vigente → 409 con el mensaje exacto")]
    public async Task Reclamo_ajeno_vigente_da_409()
    {
        var (idA, codigoA) = await ImpresoraAsync();
        var (_, codigoB) = await ImpresoraAsync("\"Cocina\",\"Mostrador\"");
        var trabajo = Trabajo();
        Assert.Equal(HttpStatusCode.OK, (await Telefono(codigoA).PostAsync($"{Trabajos}/{trabajo.Id}/reclamo", null)).StatusCode);

        var respuesta = await Telefono(codigoB).PostAsync($"{Trabajos}/{trabajo.Id}/reclamo", null);

        await AssertConflictoAsync(respuesta, "El trabajo ya lo tomó otro dispositivo.");
        Assert.Equal(idA, trabajo.DispositivoId);
        Assert.Equal(1, trabajo.Intentos);
    }

    [Fact(DisplayName = "021/RF-17: resultado true → 200 Impreso; resultado sin reclamo → 409 con el mensaje exacto")]
    public async Task Resultado_impreso_y_sin_reclamo()
    {
        var (_, codigo) = await ImpresoraAsync();
        var trabajo = Trabajo();
        var sinReclamo = Trabajo(numero: 2);
        var telefono = Telefono(codigo);
        Assert.Equal(HttpStatusCode.OK, (await telefono.PostAsync($"{Trabajos}/{trabajo.Id}/reclamo", null)).StatusCode);

        var respuesta = await telefono.PostAsync($"{Trabajos}/{trabajo.Id}/resultado", Impreso(true));
        var repetido = await telefono.PostAsync($"{Trabajos}/{trabajo.Id}/resultado", Impreso(true));
        var conflicto = await telefono.PostAsync($"{Trabajos}/{sinReclamo.Id}/resultado", Impreso(true));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("Impreso", (await LeerAsync(respuesta)).GetProperty("estado").GetString());
        Assert.Equal(HttpStatusCode.OK, repetido.StatusCode);
        Assert.Equal(EstadoTrabajoImpresion.Impreso, trabajo.Estado);
        await AssertConflictoAsync(conflicto, "El trabajo no está reclamado por este dispositivo.");
        Assert.Equal(EstadoTrabajoImpresion.Pendiente, sinReclamo.Estado);
    }

    [Fact(DisplayName = "021/RF-17: resultado sin cuerpo o sin impreso → 400 \"Datos inválidos\"")]
    public async Task Resultado_sin_impreso_da_400()
    {
        var (_, codigo) = await ImpresoraAsync();
        var trabajo = Trabajo();
        var telefono = Telefono(codigo);

        var respuesta = await telefono.PostAsync(
            $"{Trabajos}/{trabajo.Id}/resultado", new StringContent("{}", Encoding.UTF8, "application/json"));

        await AfirmacionesHttp.AssertValidacionAsync(respuesta, "impreso", "Indica si el trabajo se imprimió");
    }

    [Fact(DisplayName = "021/RF-18: trabajo de otra sucursal o de estación ajena → 404")]
    public async Task Trabajo_ajeno_da_404()
    {
        var (_, codigo) = await ImpresoraAsync();
        var norte = Trabajo(sucursal: _norte);
        var otroRestaurante = Trabajo(sucursal: _centroB);
        var mostrador = Trabajo(EstacionImpresion.Mostrador);
        var telefono = Telefono(codigo);

        foreach (var trabajo in new[] { norte, otroRestaurante, mostrador })
        {
            var reclamo = await telefono.PostAsync($"{Trabajos}/{trabajo.Id}/reclamo", null);
            var resultado = await telefono.PostAsync($"{Trabajos}/{trabajo.Id}/resultado", Impreso(false));
            Assert.Equal(HttpStatusCode.NotFound, reclamo.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, resultado.StatusCode);
            Assert.Equal(EstadoTrabajoImpresion.Pendiente, trabajo.Estado);
        }

        Assert.Equal(HttpStatusCode.NotFound,
            (await telefono.PostAsync($"{Trabajos}/{Guid.NewGuid()}/reclamo", null)).StatusCode);
    }

    [Fact(DisplayName = "021/RNF-02: los logs capturados durante las pruebas no contienen el código")]
    public async Task Los_logs_no_contienen_el_codigo()
    {
        var (_, codigo) = await ImpresoraAsync();
        var (_, deNorte) = await ImpresoraAsync(sucursal: "norte");
        var trabajo = Trabajo();
        var telefono = Telefono(codigo);

        await telefono.GetAsync(Trabajos);
        await telefono.PostAsync($"{Trabajos}/{trabajo.Id}/reclamo", null);
        await telefono.PostAsync($"{Trabajos}/{trabajo.Id}/resultado", Impreso(true));
        await telefono.PostAsync($"{Trabajos}/{Guid.NewGuid()}/reclamo", null);
        await Telefono(deNorte).GetAsync(Trabajos);
        await Telefono(new string('z', 43)).GetAsync(Trabajos);

        var mensajes = _logs.Mensajes.ToList();
        Assert.NotEmpty(mensajes);
        Assert.Contains(mensajes, m => m.Contains("Dispositivo", StringComparison.Ordinal));
        Assert.DoesNotContain(mensajes, m => m.Contains(codigo, StringComparison.Ordinal));
        Assert.DoesNotContain(mensajes, m => m.Contains(deNorte, StringComparison.Ordinal));
        Assert.DoesNotContain(mensajes, m => m.Contains(new string('z', 43), StringComparison.Ordinal));
    }

    [Fact(DisplayName = "021/RNF-04: Swagger documenta la cola del teléfono con el requisito de la cabecera X-Codigo-Dispositivo")]
    public async Task Swagger_documenta_la_cola()
    {
        var respuesta = await _fabrica.CreateClient().GetAsync("/swagger/v1/swagger.json");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var raiz = await LeerAsync(respuesta);
        var esquema = raiz.GetProperty("components").GetProperty("securitySchemes").GetProperty("Dispositivo");
        Assert.Equal("apiKey", esquema.GetProperty("type").GetString());
        Assert.Equal("header", esquema.GetProperty("in").GetString());
        Assert.Equal(Cabecera, esquema.GetProperty("name").GetString());
        var rutas = raiz.GetProperty("paths");
        var operaciones = new[]
        {
            rutas.GetProperty("/api/r/{slug}/s/{sucursal}/impresion/trabajos").GetProperty("get"),
            rutas.GetProperty("/api/r/{slug}/s/{sucursal}/impresion/trabajos/{id}/reclamo").GetProperty("post"),
            rutas.GetProperty("/api/r/{slug}/s/{sucursal}/impresion/trabajos/{id}/resultado").GetProperty("post"),
        };
        Assert.All(operaciones, o =>
        {
            var requisito = Assert.Single(o.GetProperty("security").EnumerateArray());
            Assert.True(requisito.TryGetProperty("Dispositivo", out _));
            Assert.False(requisito.TryGetProperty("Bearer", out _));
        });
    }

    private const string Cancelado = "El pedido de este trabajo fue cancelado.";

    [Fact(DisplayName = "022/RF-01: reclamar devuelve el trabajo Enviado y un ticket base64 que empieza por 1B 40")]
    public async Task Reclamo_trae_el_ticket()
    {
        var (_, codigo) = await ImpresoraAsync();
        var trabajo = Trabajo(numero: 12);

        var respuesta = await Telefono(codigo).PostAsync($"{Trabajos}/{trabajo.Id}/reclamo", null);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var json = await LeerAsync(respuesta);
        Assert.Equal(
            ["estacion", "estado", "id", "intentos", "numeroOrden", "pedidoId", "ticket"],
            json.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal("Enviado", json.GetProperty("estado").GetString());
        var bytes = Ticket(json);
        Assert.Equal([0x1B, 0x40], bytes[..2]);
        Assert.Equal([0x1D, 0x56, 0x42, 0x03], bytes[^4..]);
        Assert.Contains("ORDEN #12", Encoding.ASCII.GetString(bytes), StringComparison.Ordinal);
    }

    [Fact(DisplayName = "022/RF-02: un dispositivo de 80 mm recibe el ticket de 48 columnas y uno de 58 mm el de 32")]
    public async Task Reclamo_usa_el_ancho_del_dispositivo()
    {
        var (_, codigo58) = await ImpresoraAsync(ancho: 58);
        var (_, codigo80) = await ImpresoraAsync(ancho: 80);
        var uno = Trabajo(numero: 1);
        var dos = Trabajo(numero: 2);

        var ticket58 = Encoding.ASCII.GetString(Ticket(await LeerAsync(
            await Telefono(codigo58).PostAsync($"{Trabajos}/{uno.Id}/reclamo", null))));
        var ticket80 = Encoding.ASCII.GetString(Ticket(await LeerAsync(
            await Telefono(codigo80).PostAsync($"{Trabajos}/{dos.Id}/reclamo", null))));

        Assert.Contains(new string('-', 32) + "\n", ticket58, StringComparison.Ordinal);
        Assert.DoesNotContain(new string('-', 33), ticket58, StringComparison.Ordinal);
        Assert.Contains(new string('-', 48) + "\n", ticket80, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "022/RF-12: reclamar un trabajo cuyo pedido está Cancelada lo deja Descartado, no arma ticket y responde 409 con el detalle \"El pedido de este trabajo fue cancelado.\"")]
    public async Task Reclamo_de_pedido_cancelado_da_409()
    {
        var (_, codigo) = await ImpresoraAsync();
        var trabajo = Trabajo();
        CancelarPedido(trabajo);

        var respuesta = await Telefono(codigo).PostAsync($"{Trabajos}/{trabajo.Id}/reclamo", null);

        await AssertConflictoAsync(respuesta, Cancelado);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        Assert.False((await LeerAsync(respuesta)).TryGetProperty("ticket", out _));
        Assert.Equal(EstadoTrabajoImpresion.Descartado, trabajo.Estado);
        Assert.Equal(0, trabajo.Intentos);
    }

    [Fact(DisplayName = "022/RF-11: tras cancelar el pedido en caja, GET de la cola ya no muestra sus trabajos")]
    public async Task Tras_cancelar_en_caja_la_cola_no_muestra_el_trabajo()
    {
        var (_, codigo) = await ImpresoraAsync();
        var vigente = Trabajo(numero: 20);
        var cancelado = Trabajo(numero: 21);
        var telefono = Telefono(codigo);
        var antes = (await LeerAsync(await telefono.GetAsync(Trabajos))).EnumerateArray().ToList();
        Assert.Equal(2, antes.Count);
        _fabrica.Pedidos.Pedidos.Single(p => p.Id == cancelado.PedidoId).Confirmar();

        var cancelacion = await Admin().PostAsync(
            $"/api/r/resto-a/s/centro/tablero/pedidos/{cancelado.PedidoId}/cancelacion",
            new StringContent("""{ "motivo": "Duplicado" }""", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, cancelacion.StatusCode);

        var respuesta = await telefono.GetAsync(Trabajos);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var lista = (await LeerAsync(respuesta)).EnumerateArray().ToList();
        Assert.Equal(vigente.Id, Assert.Single(lista).GetProperty("id").GetGuid());
    }

    [Fact(DisplayName = "022/RF-12: el mismo dispositivo que repite el reclamo vigente de un pedido cancelado después recibe 409")]
    public async Task Repetir_reclamo_con_pedido_cancelado_da_409()
    {
        var (id, codigo) = await ImpresoraAsync();
        var trabajo = Trabajo();
        var telefono = Telefono(codigo);
        Assert.Equal(HttpStatusCode.OK, (await telefono.PostAsync($"{Trabajos}/{trabajo.Id}/reclamo", null)).StatusCode);
        CancelarPedido(trabajo);

        var repetido = await telefono.PostAsync($"{Trabajos}/{trabajo.Id}/reclamo", null);

        await AssertConflictoAsync(repetido, Cancelado);
        Assert.Equal(EstadoTrabajoImpresion.Enviado, trabajo.Estado);
        Assert.Equal(id, trabajo.DispositivoId);
    }

    [Fact(DisplayName = "022/RF-13: si el trabajo es Enviado vigente de otro dispositivo y el pedido se canceló, responde 409 de cancelación sin cambiar el trabajo")]
    public async Task Enviado_de_otro_con_pedido_cancelado_da_409_de_cancelacion()
    {
        var (idA, codigoA) = await ImpresoraAsync();
        var (_, codigoB) = await ImpresoraAsync();
        var trabajo = Trabajo();
        Assert.Equal(HttpStatusCode.OK, (await Telefono(codigoA).PostAsync($"{Trabajos}/{trabajo.Id}/reclamo", null)).StatusCode);
        CancelarPedido(trabajo);

        var respuesta = await Telefono(codigoB).PostAsync($"{Trabajos}/{trabajo.Id}/reclamo", null);

        await AssertConflictoAsync(respuesta, Cancelado);
        Assert.Equal(EstadoTrabajoImpresion.Enviado, trabajo.Estado);
        Assert.Equal(idA, trabajo.DispositivoId);
        Assert.Equal(1, trabajo.Intentos);
    }

    [Fact(DisplayName = "022/RNF-02: el reclamo no registra el nombre del cliente ni el ticket")]
    public async Task El_reclamo_no_registra_cliente_ni_ticket()
    {
        var (_, codigo) = await ImpresoraAsync();
        var trabajo = Trabajo();
        var cancelado = Trabajo(numero: 2);
        CancelarPedido(cancelado);
        var telefono = Telefono(codigo);

        var respuesta = await telefono.PostAsync($"{Trabajos}/{trabajo.Id}/reclamo", null);
        await telefono.PostAsync($"{Trabajos}/{cancelado.Id}/reclamo", null);

        var ticket = (await LeerAsync(respuesta)).GetProperty("ticket").GetString()!;
        var mensajes = _logs.Mensajes.ToList();
        Assert.NotEmpty(mensajes);
        Assert.DoesNotContain(mensajes, m => m.Contains("José", StringComparison.Ordinal) || m.Contains("Ñúñez", StringComparison.Ordinal));
        Assert.DoesNotContain(mensajes, m => m.Contains(ticket, StringComparison.Ordinal));
    }

    [Fact(DisplayName = "022/RF-01: Swagger documenta el reclamo con TrabajoReclamadoDto y el 409")]
    public async Task Swagger_documenta_el_reclamo()
    {
        var raiz = await LeerAsync(await _fabrica.CreateClient().GetAsync("/swagger/v1/swagger.json"));

        var reclamo = raiz.GetProperty("paths")
            .GetProperty("/api/r/{slug}/s/{sucursal}/impresion/trabajos/{id}/reclamo").GetProperty("post");
        var respuestas = reclamo.GetProperty("responses");
        var esquema = respuestas.GetProperty("200").GetProperty("content").GetProperty("application/json")
            .GetProperty("schema").GetProperty("$ref").GetString();
        Assert.EndsWith("/TrabajoReclamadoDto", esquema, StringComparison.Ordinal);
        Assert.True(respuestas.GetProperty("409").GetProperty("content").TryGetProperty("application/problem+json", out _));
    }

    private static StringContent Impreso(bool impreso) =>
        new($$"""{ "impreso": {{(impreso ? "true" : "false")}} }""", Encoding.UTF8, "application/json");

    /// <summary>Proveedor de logs que guarda cada mensaje formateado (y su excepción) de todas las categorías.</summary>
    private sealed class CapturaLogs : ILoggerProvider
    {
        public ConcurrentQueue<string> Mensajes { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Registrador(this, categoryName);

        public void Dispose()
        {
        }

        private sealed class Registrador(CapturaLogs captura, string categoria) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                captura.Mensajes.Enqueue($"{categoria}: {formatter(state, exception)} {exception}");
        }
    }
}
