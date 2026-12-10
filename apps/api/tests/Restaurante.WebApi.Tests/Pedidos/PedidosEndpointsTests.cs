using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Sucursales;
using Restaurante.WebApi.Tests.Infraestructura;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.WebApi.Tests.Pedidos;

[Collection(ColeccionApi.Nombre)]
public sealed class PedidosEndpointsTests : IDisposable
{
    // 2026-11-24 (martes) 18:00Z = 12:00 en Ciudad de México (UTC-6); la sucursal abre martes 09:00-18:00.
    private static readonly DateTimeOffset Ahora = new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset HoraDeCierre = new(2026, 11, 25, 0, 0, 0, TimeSpan.Zero);

    private const string Ruta = "/api/r/resto-a/s/centro/pedidos";

    private const string Aviso = """
        {
          "version": "2026-11-10",
          "fechaActualizacion": "2026-11-10",
          "titulo": "Aviso de privacidad",
          "responsable": { "razonSocial": "Resto A SA", "domicilio": "Calle 1", "correoContacto": "p@resto-a.mx" },
          "secciones": [ { "titulo": "Datos", "parrafos": ["Uno"] } ],
          "textoConsentimiento": "Acepto",
          "textoBienvenidaWhatsApp": "Hola"
        }
        """;

    private readonly RelojFijo _reloj = new(Ahora);
    private readonly FabricaApi _fabrica;
    private readonly RestauranteEntidad _a;
    private readonly Sucursal _centro;
    private readonly Variante _tacos;
    private readonly OpcionModificador _queso;
    private readonly Variante _agua;

    public PedidosEndpointsTests()
    {
        _fabrica = new FabricaApi
        {
            AjustarServicios = servicios =>
            {
                servicios.RemoveAll<IReloj>();
                servicios.AddSingleton<IReloj>(_reloj);
            },
        };
        File.WriteAllText(Path.Combine(_fabrica.CarpetaAvisos, "resto-a.json"), Aviso);
        _a = _fabrica.SembrarRestaurante("Resto A", "resto-a");
        _centro = SembrarSucursal("centro", "+525511111111", "C");
        var inactiva = SembrarSucursal("inactiva", "+525522222222", "I");
        inactiva.Desactivar();
        _fabrica.SembrarRestaurante("Resto Cerrado", "cerrado", activo: false);

        var categoria = Categoria.Crear(_a.Id, new DatosCategoria("Antojitos", null, 1), Ahora);
        _fabrica.Categorias.Categorias.Add(categoria);
        var platilloTacos = Platillo.Crear(_a.Id, categoria.Id, new DatosPlatillo("Tacos", null, null, 1, []), Ahora);
        var platilloAgua = Platillo.Crear(_a.Id, categoria.Id, new DatosPlatillo("Agua", null, null, 2, []), Ahora);
        _fabrica.Platillos.Platillos.AddRange([platilloTacos, platilloAgua]);
        _tacos = Variante.Crear(_a.Id, platilloTacos.Id, new DatosVariante("Regular", 130m, null), Ahora);
        _agua = Variante.Crear(_a.Id, platilloAgua.Id, new DatosVariante("Regular", 30m, null), Ahora);
        _fabrica.Variantes.Variantes.AddRange([_tacos, _agua]);
        var extras = GrupoModificadores.Crear(_a.Id, new DatosGrupoModificadores("Extras", 0, 2), Ahora);
        _fabrica.Grupos.Grupos.Add(extras);
        _queso = OpcionModificador.Crear(_a.Id, extras.Id, new DatosOpcionModificador("Queso", 5m, 1), Ahora);
        _fabrica.Opciones.Opciones.Add(_queso);
        _fabrica.Grupos.VinculosPlatillo.Add(GrupoPlatillo.Crear(_a.Id, extras.Id, platilloTacos.Id, Ahora));
    }

    public void Dispose() => _fabrica.Dispose();

    private Sucursal SembrarSucursal(string slug, string whatsApp, string prefijo)
    {
        var sucursal = Sucursal.Crear(
            _a.Id, slug,
            new DatosSucursal("Sucursal " + slug, "Calle 1", "+525500000000", whatsApp, null, prefijo, ZonasHorarias.PorDefecto),
            Ahora);
        _fabrica.Sucursales.Sucursales.Add(sucursal);
        _fabrica.Sucursales.Horarios.AddRange(Enum.GetValues<DiaSemana>().Select(d => d == DiaSemana.Martes
            ? HorarioDia.Crear(_a.Id, sucursal.Id, d, new TimeOnly(9, 0), new TimeOnly(18, 0))
            : HorarioDia.Crear(_a.Id, sucursal.Id, d, null, null)));
        return sucursal;
    }

    private static object Linea(Guid variante, int cantidad, decimal precio, params Guid[] opciones) =>
        new { varianteId = variante, opcionIds = opciones, cantidad, precioUnitario = precio };

    private object[] LineasValidas() => [Linea(_tacos.Id, 2, 135m, _queso.Id), Linea(_agua.Id, 1, 30m)];

    private static Dictionary<string, object?> Cuerpo(object[] lineas, Guid? clave = null) => new()
    {
        ["nombre"] = "José Ñúñez",
        ["telefono"] = "55 1234 5678",
        ["consentimiento"] = true,
        ["claveIdempotencia"] = clave ?? Guid.NewGuid(),
        ["totalVisto"] = 300m,
        ["lineas"] = lineas,
    };

    private static async Task<(HttpResponseMessage Respuesta, JsonElement Json)> EnviarAsync(
        HttpClient cliente, object cuerpo, string ruta = Ruta)
    {
        var respuesta = await cliente.PostAsJsonAsync(ruta, cuerpo);
        var texto = await respuesta.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(string.IsNullOrEmpty(texto) ? "{}" : texto);
        return (respuesta, json.RootElement.Clone());
    }

    [Fact(DisplayName = "015/RF-01: POST sin token registra el pedido pendiente y responde 201 con número y total")]
    public async Task Registra_y_responde_201()
    {
        var cliente = _fabrica.CreateClient();
        Assert.Null(cliente.DefaultRequestHeaders.Authorization);

        var (respuesta, json) = await EnviarAsync(cliente, Cuerpo(LineasValidas()));

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.Equal(
            $"/api/r/resto-a/s/centro/pedidos/{json.GetProperty("id").GetGuid()}", respuesta.Headers.Location?.AbsolutePath);
        Assert.Equal(1, json.GetProperty("numero").GetInt32());
        Assert.Equal("PendienteConfirmacion", json.GetProperty("estado").GetString());
        Assert.Equal(300m, json.GetProperty("total").GetDecimal());
        var pedido = Assert.Single(_fabrica.Pedidos.Pedidos);
        Assert.Equal(json.GetProperty("id").GetGuid(), pedido.Id);
        Assert.Equal(_centro.Id, pedido.SucursalId);
        Assert.Equal(_a.Id, pedido.RestauranteId);
        Assert.Equal("+525512345678", pedido.TelefonoCliente);
    }

    [Theory(DisplayName = "015/RF-02: valida nombre, teléfono, líneas y cantidades con los mensajes exactos")]
    [InlineData("nombre", "Al", "El nombre debe tener al menos 3 caracteres")]
    [InlineData("nombre", "Juan123", "El nombre sólo puede tener letras, espacios, apóstrofo y guion")]
    [InlineData("telefono", "123456789", "El teléfono debe tener 10 dígitos")]
    [InlineData("lineas[0].cantidad", 0, "La cantidad debe estar entre 1 y 99")]
    [InlineData("lineas[0].cantidad", 100, "La cantidad debe estar entre 1 y 99")]
    [InlineData("lineas", "vacias", "Agrega al menos un platillo")]
    [InlineData("lineas", "repetidas", "Hay platillos repetidos con la misma configuración")]
    [InlineData("claveIdempotencia", "ausente", "La clave del pedido es obligatoria")]
    public async Task Valida_campos(string campo, object valor, string mensaje)
    {
        var cuerpo = Cuerpo(LineasValidas());
        switch (campo)
        {
            case "nombre" or "telefono":
                cuerpo[campo] = valor;
                break;
            case "lineas[0].cantidad":
                cuerpo["lineas"] = new[] { Linea(_agua.Id, Convert.ToInt32(valor), 30m) };
                break;
            case "lineas" when (string)valor == "vacias":
                cuerpo["lineas"] = Array.Empty<object>();
                break;
            case "lineas":
                cuerpo["lineas"] = new[] { Linea(_agua.Id, 1, 30m), Linea(_agua.Id, 2, 30m) };
                break;
            default:
                cuerpo.Remove("claveIdempotencia");
                break;
        }

        var (respuesta, json) = await EnviarAsync(_fabrica.CreateClient(), cuerpo);

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Equal(
            mensaje,
            Assert.Single(json.GetProperty("errors").GetProperty(campo).EnumerateArray()).GetString());
        Assert.Empty(_fabrica.Pedidos.Pedidos);
    }

    [Fact(DisplayName = "015/RF-02: una cantidad entre comillas se rechaza (número estricto)")]
    public async Task Cantidad_como_texto_es_400()
    {
        var cuerpo = """
            {"nombre":"José Ñúñez","telefono":"5512345678","consentimiento":true,
             "claveIdempotencia":"6f1c0f0e-0000-4000-8000-000000000001","totalVisto":30,
             "lineas":[{"varianteId":"VARIANTE","opcionIds":[],"cantidad":"2","precioUnitario":30}]}
            """.Replace("VARIANTE", _agua.Id.ToString());

        var respuesta = await _fabrica.CreateClient().PostAsync(
            Ruta, new StringContent(cuerpo, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Empty(_fabrica.Pedidos.Pedidos);
    }

    [Fact(DisplayName = "015/RF-08: sin consentimiento responde 400 y no registra")]
    public async Task Sin_consentimiento_es_400()
    {
        var cuerpo = Cuerpo(LineasValidas());
        cuerpo["consentimiento"] = false;

        var (respuesta, json) = await EnviarAsync(_fabrica.CreateClient(), cuerpo);

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Equal(
            "Debes aceptar el Aviso de Privacidad",
            Assert.Single(json.GetProperty("errors").GetProperty("consentimiento").EnumerateArray()).GetString());
        Assert.Empty(_fabrica.Pedidos.Pedidos);
        Assert.Empty(_fabrica.Pedidos.Consentimientos);
    }

    [Fact(DisplayName = "015/RF-04: el total del navegador se ignora y se guarda el calculado")]
    public async Task El_total_visto_se_ignora()
    {
        var cuerpo = Cuerpo([Linea(_tacos.Id, 2, 130m)]);
        cuerpo["totalVisto"] = 1.00m;

        var (respuesta, json) = await EnviarAsync(_fabrica.CreateClient(), cuerpo);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.Equal(260m, json.GetProperty("total").GetDecimal());
        Assert.Equal(260m, Assert.Single(_fabrica.Pedidos.Pedidos).Total);
    }

    [Fact(DisplayName = "015/RF-07: la misma clave devuelve el mismo pedido con 200")]
    public async Task La_misma_clave_devuelve_200()
    {
        var cliente = _fabrica.CreateClient();
        var cuerpo = Cuerpo(LineasValidas());

        var (primera, uno) = await EnviarAsync(cliente, cuerpo);
        var (segunda, dos) = await EnviarAsync(cliente, cuerpo);

        Assert.Equal(HttpStatusCode.Created, primera.StatusCode);
        Assert.Equal(HttpStatusCode.OK, segunda.StatusCode);
        Assert.Equal(uno.GetRawText(), dos.GetRawText());
        Assert.Single(_fabrica.Pedidos.Pedidos);
    }

    [Fact(DisplayName = "015/RF-09: guarda el consentimiento con la versión vigente del aviso")]
    public async Task Guarda_el_consentimiento()
    {
        var (respuesta, json) = await EnviarAsync(_fabrica.CreateClient(), Cuerpo(LineasValidas()));

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var consentimiento = Assert.Single(_fabrica.Pedidos.Consentimientos);
        Assert.Equal("2026-11-10", consentimiento.VersionAviso);
        Assert.Equal(json.GetProperty("id").GetGuid(), consentimiento.PedidoId);
        Assert.Equal("+525512345678", consentimiento.Telefono);
    }

    [Fact(DisplayName = "015/RF-09: sin aviso válido responde 409 y no registra")]
    public async Task Sin_aviso_responde_409()
    {
        File.Delete(Path.Combine(_fabrica.CarpetaAvisos, "resto-a.json"));

        var (respuesta, json) = await EnviarAsync(_fabrica.CreateClient(), Cuerpo(LineasValidas()));

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Conflicto", json.GetProperty("title").GetString());
        Assert.Equal("Aviso de privacidad no disponible", json.GetProperty("detail").GetString());
        Assert.Empty(_fabrica.Pedidos.Pedidos);
    }

    [Fact(DisplayName = "015/RF-10: un cambio responde 409 con el detalle y el total, y no registra")]
    public async Task Un_cambio_responde_409_con_detalle()
    {
        _fabrica.Disponibilidad.Variantes.Add(VarianteAgotada.Crear(_a.Id, _centro.Id, _agua.Id, Guid.NewGuid(), Ahora));
        var cuerpo = Cuerpo([Linea(_tacos.Id, 2, 130m, _queso.Id), Linea(_agua.Id, 1, 30m)]);

        var (respuesta, json) = await EnviarAsync(_fabrica.CreateClient(), cuerpo);

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        Assert.Equal("El pedido cambió", json.GetProperty("title").GetString());
        Assert.Equal(270m, json.GetProperty("total").GetDecimal());
        var cambios = json.GetProperty("cambios").EnumerateArray().ToList();
        Assert.Equal(2, cambios.Count);
        Assert.Equal(0, cambios[0].GetProperty("indice").GetInt32());
        Assert.Equal("precio", cambios[0].GetProperty("tipo").GetString());
        Assert.Equal(130m, cambios[0].GetProperty("precioAnterior").GetDecimal());
        Assert.Equal(135m, cambios[0].GetProperty("precioNuevo").GetDecimal());
        Assert.Equal(1, cambios[1].GetProperty("indice").GetInt32());
        Assert.Equal("quitada", cambios[1].GetProperty("tipo").GetString());
        Assert.False(cambios[1].TryGetProperty("precioAnterior", out _));
        Assert.False(cambios[1].TryGetProperty("precioNuevo", out _));
        Assert.Empty(_fabrica.Pedidos.Pedidos);
    }

    [Fact(DisplayName = "015/RF-11: acepta dentro de los 30 minutos tras el cierre y rechaza después")]
    public async Task Margen_de_cierre()
    {
        var cliente = _fabrica.CreateClient();

        _reloj.Ahora = HoraDeCierre.AddMinutes(10);
        var (dentro, _) = await EnviarAsync(cliente, Cuerpo(LineasValidas()));
        _reloj.Ahora = HoraDeCierre.AddMinutes(31);
        var (fuera, json) = await EnviarAsync(cliente, Cuerpo(LineasValidas()));

        Assert.Equal(HttpStatusCode.Created, dentro.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, fuera.StatusCode);
        Assert.Equal("Conflicto", json.GetProperty("title").GetString());
        Assert.StartsWith("Estamos cerrados, abrimos ", json.GetProperty("detail").GetString());
        Assert.Single(_fabrica.Pedidos.Pedidos);
    }

    [Theory(DisplayName = "015/RF-12: sucursal o restaurante no disponibles dan 404")]
    [InlineData("/api/r/resto-a/s/inactiva/pedidos")]
    [InlineData("/api/r/resto-a/s/no-existe/pedidos")]
    [InlineData("/api/r/cerrado/s/centro/pedidos")]
    [InlineData("/api/r/no-existe/s/centro/pedidos")]
    public async Task No_disponibles_dan_404(string ruta)
    {
        var (respuesta, _) = await EnviarAsync(_fabrica.CreateClient(), Cuerpo(LineasValidas()), ruta);

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        Assert.Empty(_fabrica.Pedidos.Pedidos);
    }

    [Fact(DisplayName = "015/RNF-01: una variante de otro restaurante se responde como quitada")]
    public async Task Variante_de_otro_restaurante_es_quitada()
    {
        var otro = _fabrica.SembrarRestaurante("Resto B", "resto-b");
        var categoria = Categoria.Crear(otro.Id, new DatosCategoria("Ajena", null, 1), Ahora);
        _fabrica.Categorias.Categorias.Add(categoria);
        var platillo = Platillo.Crear(otro.Id, categoria.Id, new DatosPlatillo("Ajeno", null, null, 1, []), Ahora);
        _fabrica.Platillos.Platillos.Add(platillo);
        var ajena = Variante.Crear(otro.Id, platillo.Id, new DatosVariante("Regular", 10m, null), Ahora);
        _fabrica.Variantes.Variantes.Add(ajena);

        var (respuesta, json) = await EnviarAsync(_fabrica.CreateClient(), Cuerpo([Linea(ajena.Id, 1, 10m)]));

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        var cambio = Assert.Single(json.GetProperty("cambios").EnumerateArray());
        Assert.Equal("quitada", cambio.GetProperty("tipo").GetString());
        Assert.Equal(0m, json.GetProperty("total").GetDecimal());
        Assert.Empty(_fabrica.Pedidos.Pedidos);
    }
}
