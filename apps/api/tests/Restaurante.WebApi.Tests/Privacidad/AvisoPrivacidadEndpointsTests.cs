using System.Net;
using System.Text.Json;
using Restaurante.WebApi.Tests.Infraestructura;

namespace Restaurante.WebApi.Tests.Privacidad;

[Collection(ColeccionApi.Nombre)]
public sealed class AvisoPrivacidadEndpointsTests : IDisposable
{
    private readonly FabricaApi _fabrica = new();

    public AvisoPrivacidadEndpointsTests()
    {
        _fabrica.SembrarRestaurante("La Esquina", "la-esquina");
        _fabrica.SembrarRestaurante("Cerrado", "cerrado", activo: false);
    }

    public void Dispose() => _fabrica.Dispose();

    private const string AvisoCompleto = """
        {
          "version": "1.0",
          "fechaActualizacion": "2026-11-10",
          "titulo": "Aviso de privacidad",
          "responsable": {
            "razonSocial": "La Esquina SA de CV",
            "nombreComercial": "  ",
            "domicilio": "Calle 1",
            "correoContacto": "privacidad@laesquina.mx"
          },
          "secciones": [ { "titulo": "Datos", "parrafos": ["Uno", "Dos"] } ],
          "textoConsentimiento": "Acepto el aviso",
          "textoBienvenidaWhatsApp": "Hola, bienvenido"
        }
        """;

    [Fact(DisplayName = "014/RF-05: GET sin token devuelve el aviso vigente")]
    public async Task Devuelve_el_aviso_sin_token()
    {
        File.WriteAllText(Path.Combine(_fabrica.CarpetaAvisos, "la-esquina.json"), AvisoCompleto);

        var cliente = _fabrica.CreateClient();
        Assert.Null(cliente.DefaultRequestHeaders.Authorization);
        var respuesta = await cliente.GetAsync("/api/r/la-esquina/aviso-privacidad");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        var raiz = json.RootElement;
        Assert.Equal("1.0", raiz.GetProperty("version").GetString());
        Assert.Equal("2026-11-10", raiz.GetProperty("fechaActualizacion").GetString());
        Assert.Equal("Aviso de privacidad", raiz.GetProperty("titulo").GetString());
        var responsable = raiz.GetProperty("responsable");
        Assert.Equal("La Esquina SA de CV", responsable.GetProperty("razonSocial").GetString());
        Assert.Equal(JsonValueKind.Null, responsable.GetProperty("nombreComercial").ValueKind);
        Assert.Equal("Calle 1", responsable.GetProperty("domicilio").GetString());
        Assert.Equal("privacidad@laesquina.mx", responsable.GetProperty("correoContacto").GetString());
        Assert.Equal(JsonValueKind.Null, responsable.GetProperty("telefonoContacto").ValueKind);
        var seccion = Assert.Single(raiz.GetProperty("secciones").EnumerateArray());
        Assert.Equal("Datos", seccion.GetProperty("titulo").GetString());
        Assert.Equal(["Uno", "Dos"], seccion.GetProperty("parrafos").EnumerateArray().Select(p => p.GetString()));
        Assert.Equal("Acepto el aviso", raiz.GetProperty("textoConsentimiento").GetString());
        Assert.Equal("Hola, bienvenido", raiz.GetProperty("textoBienvenidaWhatsApp").GetString());
    }

    [Fact(DisplayName = "014/RF-05: el slug con mayúsculas sirve el aviso propio y no el predeterminado")]
    public async Task Normaliza_el_slug_a_minusculas()
    {
        File.WriteAllText(Path.Combine(_fabrica.CarpetaAvisos, "la-esquina.json"), AvisoCompleto);
        File.WriteAllText(
            Path.Combine(_fabrica.CarpetaAvisos, "_predeterminado.json"),
            AvisoCompleto.Replace("La Esquina SA de CV", "Predeterminado SA"));

        var respuesta = await _fabrica.CreateClient().GetAsync("/api/r/La-Esquina/aviso-privacidad");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(
            "La Esquina SA de CV",
            json.RootElement.GetProperty("responsable").GetProperty("razonSocial").GetString());
    }

    [Fact(DisplayName = "014/RF-05: los párrafos nulos o en blanco no se devuelven")]
    public async Task Filtra_parrafos_en_blanco()
    {
        File.WriteAllText(
            Path.Combine(_fabrica.CarpetaAvisos, "la-esquina.json"),
            AvisoCompleto.Replace("[\"Uno\", \"Dos\"]", "[\"Uno\", null, \"  \", \"\", \"Dos\"]"));

        var respuesta = await _fabrica.CreateClient().GetAsync("/api/r/la-esquina/aviso-privacidad");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        var seccion = Assert.Single(json.RootElement.GetProperty("secciones").EnumerateArray());
        Assert.Equal(["Uno", "Dos"], seccion.GetProperty("parrafos").EnumerateArray().Select(p => p.GetString()));
    }

    [Theory(DisplayName = "014/RF-06: restaurante inexistente o inactivo y aviso no disponible dan 404")]
    [InlineData("no-existe", "title", "Restaurante no disponible")]
    [InlineData("cerrado", "title", "Restaurante no disponible")]
    [InlineData("la-esquina", "detail", "Aviso de privacidad no disponible")]
    public async Task Da_404(string slug, string propiedad, string mensaje)
    {
        var respuesta = await _fabrica.CreateClient().GetAsync($"/api/r/{slug}/aviso-privacidad");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(mensaje, json.RootElement.GetProperty(propiedad).GetString());
    }
}
