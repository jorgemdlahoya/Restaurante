using System.Text.Encodings.Web;
using System.Text.Json;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Infrastructure.WhatsApp;

/// <summary>
/// Mensajero simulado (023/RF-24): en lugar de llamar a la Cloud API, guarda cada mensaje en el buzón con el mismo
/// JSON que se enviaría a <c>/messages</c> (<c>to</c> es el teléfono sin <c>+</c>). Guarda en el momento.
/// </summary>
public sealed class MensajeroWhatsAppBuzon(IBuzonWhatsAppRepository buzon, IReloj reloj) : IMensajeroWhatsApp
{
    private static readonly JsonWriterOptions OpcionesEscritura = new()
    {
        // Acentos, ¿ y … legibles en el buzón; el JSON sigue siendo válido.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public async Task EnviarAsync(
        Guid restauranteId, Guid sucursalId, string telefono, MensajeSalienteWhatsApp mensaje, CancellationToken ct)
    {
        var tipo = mensaje switch
        {
            MensajeSalienteWhatsApp.Texto => "text",
            MensajeSalienteWhatsApp.Lista => "list",
            MensajeSalienteWhatsApp.Botones => "button",
            _ => throw new ArgumentOutOfRangeException(nameof(mensaje), "Tipo de mensaje saliente no soportado."),
        };

        buzon.Agregar(MensajeBuzonWhatsApp.Crear(
            restauranteId, sucursalId, telefono, tipo, Serializar(telefono, mensaje), reloj.Ahora));
        await buzon.GuardarCambiosAsync(ct);
    }

    private static string Serializar(string telefono, MensajeSalienteWhatsApp mensaje)
    {
        using var flujo = new MemoryStream();
        using (var json = new Utf8JsonWriter(flujo, OpcionesEscritura))
        {
            json.WriteStartObject();
            json.WriteString("messaging_product", "whatsapp");
            json.WriteString("recipient_type", "individual");
            json.WriteString("to", telefono.TrimStart('+'));
            switch (mensaje)
            {
                case MensajeSalienteWhatsApp.Texto texto:
                    json.WriteString("type", "text");
                    json.WriteStartObject("text");
                    json.WriteString("body", texto.Cuerpo);
                    json.WriteEndObject();
                    break;
                case MensajeSalienteWhatsApp.Lista lista:
                    EscribirLista(json, lista);
                    break;
                case MensajeSalienteWhatsApp.Botones botones:
                    EscribirBotones(json, botones);
                    break;
            }

            json.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(flujo.ToArray());
    }

    private static void EscribirLista(Utf8JsonWriter json, MensajeSalienteWhatsApp.Lista lista)
    {
        json.WriteString("type", "interactive");
        json.WriteStartObject("interactive");
        json.WriteString("type", "list");
        json.WriteStartObject("body");
        json.WriteString("text", lista.Cuerpo);
        json.WriteEndObject();
        json.WriteStartObject("action");
        json.WriteString("button", lista.TextoBoton);
        json.WriteStartArray("sections");
        json.WriteStartObject();
        json.WriteStartArray("rows");
        foreach (var fila in lista.Filas)
        {
            json.WriteStartObject();
            json.WriteString("id", fila.Id);
            json.WriteString("title", fila.Titulo);
            if (!string.IsNullOrEmpty(fila.Descripcion))
            {
                json.WriteString("description", fila.Descripcion);
            }

            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
        json.WriteEndArray();
        json.WriteEndObject();
        json.WriteEndObject();
    }

    private static void EscribirBotones(Utf8JsonWriter json, MensajeSalienteWhatsApp.Botones botones)
    {
        json.WriteString("type", "interactive");
        json.WriteStartObject("interactive");
        json.WriteString("type", "button");
        json.WriteStartObject("body");
        json.WriteString("text", botones.Cuerpo);
        json.WriteEndObject();
        json.WriteStartObject("action");
        json.WriteStartArray("buttons");
        foreach (var boton in botones.Opciones)
        {
            json.WriteStartObject();
            json.WriteString("type", "reply");
            json.WriteStartObject("reply");
            json.WriteString("id", boton.Id);
            json.WriteString("title", boton.Titulo);
            json.WriteEndObject();
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
        json.WriteEndObject();
    }
}
