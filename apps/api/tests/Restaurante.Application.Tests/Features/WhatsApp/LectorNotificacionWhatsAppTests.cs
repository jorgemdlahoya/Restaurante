using Restaurante.Application.Features.WhatsApp.Recepcion;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Tests.Features.WhatsApp;

public class LectorNotificacionWhatsAppTests
{
    [Fact(DisplayName = "023/RF-03: lee un mensaje de texto, una respuesta de lista y una de botón con su id, wa_id, phone_number_id y fecha")]
    public void Lee_texto_lista_y_boton()
    {
        var json = CargasMeta.Lote("111",
            ("5215512345678", "wamid.1", "1893456000", CargasMeta.CuerpoTexto),
            ("5215512345678", "wamid.2", "1893456001", CargasMeta.CuerpoLista),
            ("5215512345678", "wamid.3", "1893456002", CargasMeta.CuerpoBoton));

        var mensajes = LectorNotificacionWhatsApp.Leer(json);

        Assert.Equal(3, mensajes.Count);
        Assert.Equal(
            new MensajeRecibidoWhatsApp("wamid.1", "111", "5215512345678", DateTimeOffset.FromUnixTimeSeconds(1893456000),
                TipoMensajeEntrante.Texto, "hola", null),
            mensajes[0]);
        Assert.Equal(TipoMensajeEntrante.RespuestaLista, mensajes[1].Tipo);
        Assert.Equal("cat:abc", mensajes[1].IdRespuesta);
        Assert.Null(mensajes[1].Texto);
        Assert.Equal(TipoMensajeEntrante.RespuestaBoton, mensajes[2].Tipo);
        Assert.Equal("volver:cats", mensajes[2].IdRespuesta);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1893456002), mensajes[2].FechaEnvio);
    }

    [Fact(DisplayName = "023/RF-03: una imagen se lee como Otro")]
    public void Imagen_es_otro()
    {
        var json = CargasMeta.Mensaje("111", "5215512345678", "wamid.1", "1893456000", CargasMeta.CuerpoImagen);

        var mensaje = Assert.Single(LectorNotificacionWhatsApp.Leer(json));

        Assert.Equal(TipoMensajeEntrante.Otro, mensaje.Tipo);
        Assert.Null(mensaje.Texto);
        Assert.Null(mensaje.IdRespuesta);
    }

    [Fact(DisplayName = "023/RF-03: una notificación sólo con statuses da lista vacía")]
    public void Solo_statuses_da_vacio()
    {
        const string json = """
            {"object":"whatsapp_business_account","entry":[{"id":"WABA1","changes":[{"field":"messages","value":{
            "messaging_product":"whatsapp","metadata":{"display_phone_number":"15550001111","phone_number_id":"111"},
            "statuses":[{"id":"wamid.9","status":"delivered","timestamp":"1893456000","recipient_id":"5215512345678"}]}}]}]}
            """;

        Assert.Empty(LectorNotificacionWhatsApp.Leer(json));
    }

    [Fact(DisplayName = "023/RF-03: varios entries y changes dan todos los mensajes")]
    public void Varios_entries_y_changes()
    {
        var c1 = CargasMeta.Change("111", ("5215512345678", "wamid.1", "1893456000", CargasMeta.CuerpoTexto));
        var c2 = CargasMeta.Change("222", ("5215587654321", "wamid.2", "1893456001", CargasMeta.CuerpoTexto));
        var c3 = CargasMeta.Change("333", ("5215511112222", "wamid.3", "1893456002", CargasMeta.CuerpoTexto));
        var json = $$"""
            {"object":"whatsapp_business_account","entry":[
            {"id":"A","changes":[{{c1}},{{c2}}]},{"id":"B","changes":[{{c3}}]}]}
            """;

        var mensajes = LectorNotificacionWhatsApp.Leer(json);

        Assert.Equal(["wamid.1", "wamid.2", "wamid.3"], mensajes.Select(m => m.IdWhatsApp));
        Assert.Equal(["111", "222", "333"], mensajes.Select(m => m.PhoneNumberId));
    }

    [Theory(DisplayName = "023/RF-03: JSON roto da lista vacía")]
    [InlineData("{no es json")]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("""{"entry":"x"}""")]
    [InlineData("""{"entry":[{"changes":[{"value":{"messages":[{"id":"a"}]}}]}]}""")]
    public void Json_roto_da_vacio(string json)
    {
        Assert.Empty(LectorNotificacionWhatsApp.Leer(json));
    }
}
