using System.Text.Json.Nodes;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Infrastructure.Persistencia;
using Restaurante.Infrastructure.Tests.Persistencia;
using Restaurante.Infrastructure.WhatsApp;

namespace Restaurante.Infrastructure.Tests.WhatsApp;

/// <summary>El mensajero del buzón simulado guarda cada envío con el JSON de la Cloud API (023/RF-24).</summary>
[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class MensajeroWhatsAppBuzonTests(PostgresFixture postgres)
{
    private const string Cliente = "+525512345678";
    private static readonly DateTimeOffset Ahora = SemillaVerificacion.Ahora;

    private sealed class RelojFijo(DateTimeOffset ahora) : IReloj
    {
        public DateTimeOffset Ahora { get; } = ahora;
    }

    [Fact(DisplayName = "023/RF-24: un texto, una lista y unos botones se guardan con el JSON de la Cloud API")]
    public async Task Texto_lista_y_botones_se_guardan_con_el_json_de_la_cloud_api()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "wa-rf24");

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s))
        {
            var mensajero = new MensajeroWhatsAppBuzon(new BuzonWhatsAppRepository(ctx), new RelojFijo(Ahora));
            await mensajero.EnviarAsync(r, s, Cliente, new MensajeSalienteWhatsApp.Texto("Hola, ¿qué tal? …"), default);
            await mensajero.EnviarAsync(
                r, s, Cliente,
                new MensajeSalienteWhatsApp.Lista(
                    "Elige una categoría.", "Ver categorías",
                    [new FilaLista("cat:1", "Tacos", null), new FilaLista("cat:2", "Postres", "$85.00 · Dulce")]),
                default);
            await mensajero.EnviarAsync(
                r, s, Cliente,
                new MensajeSalienteWhatsApp.Botones(
                    "¿Qué quieres hacer?",
                    [new BotonRespuesta("plas:1:1", "Ver platillos"), new BotonRespuesta("volver:cats", "Ver categorías")]),
                default);
        }

        await using var lectura = PostgresFixture.CrearContexto(cadena, r, s);
        var guardados = await new BuzonWhatsAppRepository(lectura).ListarPorTelefonoAsync(Cliente, default);

        Assert.Equal(["text", "list", "button"], guardados.Select(m => m.Tipo).ToArray());
        Assert.All(guardados, m => Assert.Equal(r, m.RestauranteId));
        Assert.All(guardados, m => Assert.Equal(s, m.SucursalId));

        var texto = JsonNode.Parse("""
            {"messaging_product":"whatsapp","recipient_type":"individual","to":"525512345678","type":"text",
             "text":{"body":"Hola, ¿qué tal? …"}}
            """);
        var lista = JsonNode.Parse("""
            {"messaging_product":"whatsapp","recipient_type":"individual","to":"525512345678","type":"interactive",
             "interactive":{"type":"list","body":{"text":"Elige una categoría."},
               "action":{"button":"Ver categorías","sections":[{"rows":[
                 {"id":"cat:1","title":"Tacos"},
                 {"id":"cat:2","title":"Postres","description":"$85.00 · Dulce"}]}]}}}
            """);
        var botones = JsonNode.Parse("""
            {"messaging_product":"whatsapp","recipient_type":"individual","to":"525512345678","type":"interactive",
             "interactive":{"type":"button","body":{"text":"¿Qué quieres hacer?"},
               "action":{"buttons":[
                 {"type":"reply","reply":{"id":"plas:1:1","title":"Ver platillos"}},
                 {"type":"reply","reply":{"id":"volver:cats","title":"Ver categorías"}}]}}}
            """);
        Assert.True(JsonNode.DeepEquals(texto, JsonNode.Parse(guardados[0].Contenido)), guardados[0].Contenido);
        Assert.True(JsonNode.DeepEquals(lista, JsonNode.Parse(guardados[1].Contenido)), guardados[1].Contenido);
        Assert.True(JsonNode.DeepEquals(botones, JsonNode.Parse(guardados[2].Contenido)), guardados[2].Contenido);
    }
}
