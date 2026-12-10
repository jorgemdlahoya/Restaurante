using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Sucursales;
using Restaurante.WebApi.Configuracion;
using Restaurante.WebApi.Tests.Infraestructura;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.WebApi.Tests.Pedidos;

/// <summary>Respuesta del registro con el código de confirmación (016/HU-01) a través del API.</summary>
[Collection(ColeccionApi.Nombre)]
public sealed partial class RegistroPedidoCodigoTests : IDisposable
{
    // 2026-11-24 (martes) 18:00Z = 12:00 en Ciudad de México (UTC-6); la sucursal abre martes 09:00-18:00.
    private static readonly DateTimeOffset Ahora = new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero);
    private const string Ruta = "/api/r/resto-a/s/centro/pedidos";
    private const string Telefono = "+525512345678";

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
    private FabricaApi _fabrica = null!;
    private RestauranteEntidad _a = null!;
    private Sucursal _centro = null!;
    private Variante _agua = null!;

    public RegistroPedidoCodigoTests() => Preparar(modoPruebas: false);

    public void Dispose() => _fabrica.Dispose();

    private void Preparar(bool modoPruebas)
    {
        _fabrica?.Dispose();
        _fabrica = new FabricaApi(modoPruebas ? FabricaApi.AjustarModoPruebas : null)
        {
            AjustarServicios = servicios =>
            {
                servicios.RemoveAll<IReloj>();
                servicios.AddSingleton<IReloj>(_reloj);
            },
        };
        File.WriteAllText(Path.Combine(_fabrica.CarpetaAvisos, "resto-a.json"), Aviso);
        _a = _fabrica.SembrarRestaurante("Resto A", "resto-a");
        _centro = Sucursal.Crear(
            _a.Id, "centro",
            new DatosSucursal("Centro", "Calle 1", "+525500000000", "+525511111111", null, "C", ZonasHorarias.PorDefecto),
            Ahora);
        _fabrica.Sucursales.Sucursales.Add(_centro);
        _fabrica.Sucursales.Horarios.AddRange(Enum.GetValues<DiaSemana>().Select(d => d == DiaSemana.Martes
            ? HorarioDia.Crear(_a.Id, _centro.Id, d, new TimeOnly(9, 0), new TimeOnly(18, 0))
            : HorarioDia.Crear(_a.Id, _centro.Id, d, null, null)));

        var categoria = Categoria.Crear(_a.Id, new DatosCategoria("Bebidas", null, 1), Ahora);
        _fabrica.Categorias.Categorias.Add(categoria);
        var platillo = Platillo.Crear(_a.Id, categoria.Id, new DatosPlatillo("Agua", null, null, 1, []), Ahora);
        _fabrica.Platillos.Platillos.Add(platillo);
        _agua = Variante.Crear(_a.Id, platillo.Id, new DatosVariante("Regular", 30m, null), Ahora);
        _fabrica.Variantes.Variantes.Add(_agua);
    }

    private Dictionary<string, object?> Cuerpo(Guid? clave = null) => new()
    {
        ["nombre"] = "José Ñúñez",
        ["telefono"] = "55 1234 5678",
        ["consentimiento"] = true,
        ["claveIdempotencia"] = clave ?? Guid.NewGuid(),
        ["lineas"] = new object[] { new { varianteId = _agua.Id, opcionIds = Array.Empty<Guid>(), cantidad = 1, precioUnitario = 30m } },
    };

    private async Task<(HttpResponseMessage Respuesta, string Texto, JsonElement Json)> RegistrarAsync(Guid? clave = null)
    {
        var respuesta = await _fabrica.CreateClient().PostAsJsonAsync(Ruta, Cuerpo(clave));
        var texto = await respuesta.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(texto);
        return (respuesta, texto, json.RootElement.Clone());
    }

    private static string CodigoDelTexto(string texto) => RegexCodigo().Match(texto).Groups[1].Value;

    [GeneratedRegex(@" es (\d{4})\. ")]
    private static partial Regex RegexCodigo();

    [Fact(DisplayName = "016/RF-01: el 201 trae codigoEnviado y el enviador recibió el código")]
    public async Task El_201_trae_codigo_enviado()
    {
        var (respuesta, _, json) = await RegistrarAsync();

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.True(json.GetProperty("codigoEnviado").GetBoolean());
        Assert.Equal(1, json.GetProperty("numero").GetInt32());
        var (numeroSucursal, telefonoCliente, texto) = Assert.Single(_fabrica.WhatsApp.Mensajes);
        Assert.Equal(("+525511111111", Telefono), (numeroSucursal, telefonoCliente));
        Assert.Equal(
            $"Tu código para confirmar el pedido #1 en Resto A es {CodigoDelTexto(texto)}. Vence en 10 minutos.", texto);
        var verificacion = Assert.Single(_fabrica.Pedidos.Verificaciones);
        Assert.Equal(json.GetProperty("id").GetGuid(), verificacion.PedidoId);
    }

    [Fact(DisplayName = "016/RF-02: el 200 de una clave repetida no reenvía ni trae codigoPrueba")]
    public async Task El_200_repetido_no_reenvia()
    {
        Preparar(modoPruebas: true);
        var clave = Guid.NewGuid();
        await RegistrarAsync(clave);

        var (respuesta, _, json) = await RegistrarAsync(clave);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.True(json.GetProperty("codigoEnviado").GetBoolean());
        Assert.False(json.TryGetProperty("codigoPrueba", out _));
        Assert.Single(_fabrica.WhatsApp.Mensajes);
    }

    [Fact(DisplayName = "016/RF-03: si el enviador lanza, el 201 trae codigoEnviado false")]
    public async Task Si_el_enviador_lanza_responde_201_sin_codigo_enviado()
    {
        _fabrica.WhatsApp.Lanzar = true;

        var (respuesta, _, json) = await RegistrarAsync();

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.False(json.GetProperty("codigoEnviado").GetBoolean());
        Assert.Single(_fabrica.Pedidos.Pedidos);
    }

    [Fact(DisplayName = "016/RF-04: con el modo apagado el JSON no tiene codigoPrueba")]
    public async Task Modo_apagado_sin_codigo_de_prueba()
    {
        var (respuesta, texto, json) = await RegistrarAsync();

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.False(json.TryGetProperty("codigoPrueba", out _));
        Assert.Equal(
            ["codigoEnviado", "estado", "id", "numero", "total"],
            json.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        var codigo = CodigoDelTexto(Assert.Single(_fabrica.WhatsApp.Mensajes).Texto);
        Assert.DoesNotContain($"\"{codigo}\"", texto);
    }

    [Fact(DisplayName = "016/RF-04: con el modo de pruebas el JSON trae codigoPrueba")]
    public async Task Modo_de_pruebas_con_codigo_de_prueba()
    {
        Preparar(modoPruebas: true);

        var (_, _, json) = await RegistrarAsync();

        var codigo = CodigoDelTexto(Assert.Single(_fabrica.WhatsApp.Mensajes).Texto);
        Assert.Equal(codigo, json.GetProperty("codigoPrueba").GetString());
    }

    [Theory(DisplayName = "016/RF-04: WHATSAPP_MODO_PRUEBAS sólo con true enciende el modo de pruebas")]
    [InlineData("true", true)]
    [InlineData(" TRUE ", true)]
    [InlineData("false", false)]
    [InlineData("1", false)]
    [InlineData("si", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Variable_de_modo_de_pruebas(string? valor, bool esperado)
    {
        var entorno = FabricaApi.EntornoValido();
        entorno["WHATSAPP_MODO_PRUEBAS"] = valor;

        var configuracion = ConfiguracionEntorno.Cargar(entorno);

        Assert.True(configuracion.EsValida);
        Assert.Equal(esperado, configuracion.ModoPruebasWhatsApp);
    }

    [Fact(DisplayName = "016/RF-11: 429 con el mensaje exacto")]
    public async Task Responde_429_con_el_mensaje_exacto()
    {
        for (var i = 0; i < 5; i++)
        {
            _fabrica.Pedidos.Envios.Add(EnvioCodigo.Crear(_a.Id, _centro.Id, Guid.NewGuid(), Telefono, Ahora.AddMinutes(-30), true));
        }

        var (respuesta, _, json) = await RegistrarAsync();

        Assert.Equal(HttpStatusCode.TooManyRequests, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        Assert.Equal(429, json.GetProperty("status").GetInt32());
        Assert.Equal("Demasiadas solicitudes", json.GetProperty("title").GetString());
        Assert.Equal("Demasiados códigos para este número. Inténtalo más tarde", json.GetProperty("detail").GetString());
        Assert.Empty(_fabrica.Pedidos.Pedidos);
        Assert.Empty(_fabrica.WhatsApp.Mensajes);
    }
}
