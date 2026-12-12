namespace Restaurante.Application.Tests.Features.WhatsApp;

/// <summary>Cargas con la forma real de la notificación de la Cloud API de Meta.</summary>
internal static class CargasMeta
{
    public const string CuerpoTexto = """
        "type":"text","text":{"body":"hola"}
        """;

    public const string CuerpoLista = """
        "type":"interactive","interactive":{"type":"list_reply","list_reply":{"id":"cat:abc","title":"Tacos"}}
        """;

    public const string CuerpoBoton = """
        "type":"interactive","interactive":{"type":"button_reply","button_reply":{"id":"volver:cats","title":"Ver categorías"}}
        """;

    public const string CuerpoImagen = """
        "type":"image","image":{"mime_type":"image/jpeg","sha256":"x","id":"media1"}
        """;

    public static string Mensaje(string phoneNumberId, string waId, string id, string timestamp, string cuerpo) =>
        Lote(phoneNumberId, (waId, id, timestamp, cuerpo));

    public static string Lote(string phoneNumberId, params (string WaId, string Id, string Timestamp, string Cuerpo)[] mensajes) =>
        $$"""{"object":"whatsapp_business_account","entry":[{{Entry(phoneNumberId, mensajes)}}]}""";

    /// <summary>Un <c>entry</c> con un solo <c>change</c>.</summary>
    public static string Entry(string phoneNumberId, params (string WaId, string Id, string Timestamp, string Cuerpo)[] mensajes) =>
        $$"""{"id":"WABA1","changes":[{{Change(phoneNumberId, mensajes)}}]}""";

    public static string Change(string phoneNumberId, params (string WaId, string Id, string Timestamp, string Cuerpo)[] mensajes)
    {
        var lista = string.Join(",", mensajes.Select(m =>
            $$"""{"from":"{{m.WaId}}","id":"{{m.Id}}","timestamp":"{{m.Timestamp}}",{{m.Cuerpo}}}"""));
        var contacto = mensajes.Length > 0 ? mensajes[0].WaId : "0";
        return $$$"""
            {"field":"messages","value":{"messaging_product":"whatsapp",
            "metadata":{"display_phone_number":"15550001111","phone_number_id":"{{{phoneNumberId}}}"},
            "contacts":[{"profile":{"name":"Cliente"},"wa_id":"{{{contacto}}}"}],
            "messages":[{{{lista}}}]}}
            """;
    }
}
