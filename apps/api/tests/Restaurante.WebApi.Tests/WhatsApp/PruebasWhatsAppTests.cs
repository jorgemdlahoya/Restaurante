using System.Net;
using System.Text.Json;
using Restaurante.Domain.WhatsApp;
using Restaurante.WebApi.Tests.Infraestructura;

namespace Restaurante.WebApi.Tests.WhatsApp;

/// <summary>Consulta del buzón simulado de WhatsApp, sólo con <c>WHATSAPP_MODO_PRUEBAS=true</c> (023/RF-25).</summary>
[Collection(ColeccionApi.Nombre)]
public sealed class PruebasWhatsAppTests
{
    private const string Telefono = "+525511112222";
    private static readonly DateTimeOffset Ahora = new(2026, 12, 12, 18, 0, 0, TimeSpan.Zero);

    private static string Ruta(string telefono) => $"/api/pruebas/whatsapp/mensajes?telefono={Uri.EscapeDataString(telefono)}";

    private static void Sembrar(FabricaApi fabrica)
    {
        var restauranteId = Guid.NewGuid();
        var sucursalId = Guid.NewGuid();
        // Fuera de orden a propósito: la consulta ordena por fecha ascendente.
        fabrica.WhatsAppAlmacen.Buzon.Add(MensajeBuzonWhatsApp.Crear(
            restauranteId, sucursalId, Telefono, "text", """{"type":"text","text":{"body":"segundo"}}""", Ahora.AddSeconds(5)));
        fabrica.WhatsAppAlmacen.Buzon.Add(MensajeBuzonWhatsApp.Crear(
            restauranteId, sucursalId, Telefono, "list", """{"type":"interactive"}""", Ahora));
        fabrica.WhatsAppAlmacen.Buzon.Add(MensajeBuzonWhatsApp.Crear(
            restauranteId, sucursalId, "+525533334444", "text", """{"type":"text","text":{"body":"ajeno"}}""", Ahora));
    }

    [Fact(DisplayName = "023/RF-25: con modo de pruebas la consulta devuelve fecha, tipo y contenido como objeto, por fecha ascendente y sólo del teléfono")]
    public async Task Con_modo_de_pruebas_devuelve_los_mensajes_del_telefono()
    {
        using var fabrica = new FabricaApi(FabricaApi.AjustarModoPruebas);
        Sembrar(fabrica);
        using var http = fabrica.CreateClient();

        var respuesta = await http.GetAsync(Ruta(Telefono));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var mensajes = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(2, mensajes.GetArrayLength());
        Assert.Equal("list", mensajes[0].GetProperty("tipo").GetString());
        Assert.Equal(JsonValueKind.Object, mensajes[0].GetProperty("contenido").ValueKind);
        Assert.Equal(Ahora, mensajes[0].GetProperty("fecha").GetDateTimeOffset());
        Assert.Equal("text", mensajes[1].GetProperty("tipo").GetString());
        Assert.Equal("segundo", mensajes[1].GetProperty("contenido").GetProperty("text").GetProperty("body").GetString());
    }

    [Fact(DisplayName = "023/RF-25: un teléfono sin mensajes devuelve una lista vacía")]
    public async Task Telefono_sin_mensajes_devuelve_lista_vacia()
    {
        using var fabrica = new FabricaApi(FabricaApi.AjustarModoPruebas);
        using var http = fabrica.CreateClient();

        var respuesta = await http.GetAsync(Ruta(Telefono));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(0, JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync()).RootElement.GetArrayLength());
    }

    [Theory(DisplayName = "023/RF-25: sin modo de pruebas → 404")]
    [InlineData("false")]
    [InlineData("")]
    public async Task Sin_modo_de_pruebas_da_404(string valor)
    {
        using var fabrica = new FabricaApi(e => e["WHATSAPP_MODO_PRUEBAS"] = valor);
        Sembrar(fabrica);
        using var http = fabrica.CreateClient();

        var respuesta = await http.GetAsync(Ruta(Telefono));

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    [Theory(DisplayName = "023/RF-25: teléfono inválido → 400")]
    [InlineData("")]
    [InlineData("5511112222")]
    [InlineData("+15511112222")]
    [InlineData("+52551111222")]
    [InlineData("abc")]
    public async Task Telefono_invalido_da_400(string telefono)
    {
        using var fabrica = new FabricaApi(FabricaApi.AjustarModoPruebas);
        using var http = fabrica.CreateClient();

        var respuesta = await http.GetAsync(Ruta(telefono));

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        var problema = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync()).RootElement;
        Assert.True(problema.GetProperty("errors").TryGetProperty("telefono", out _));
    }

    [Fact(DisplayName = "023/RF-25: sin el parámetro teléfono → 400")]
    public async Task Sin_telefono_da_400()
    {
        using var fabrica = new FabricaApi(FabricaApi.AjustarModoPruebas);
        using var http = fabrica.CreateClient();

        var respuesta = await http.GetAsync("/api/pruebas/whatsapp/mensajes");

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }
}
