using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Features.WhatsApp.Recepcion;

/// <summary>Lee los mensajes de la notificación de Meta (023/RF-03). Tolerante: lo ilegible se descarta.</summary>
public static class LectorNotificacionWhatsApp
{
    public static IReadOnlyList<MensajeRecibidoWhatsApp> Leer(string json, ILogger? log = null)
    {
        var resultado = new List<MensajeRecibidoWhatsApp>();
        try
        {
            using var documento = JsonDocument.Parse(json);
            foreach (var entrada in Arreglo(documento.RootElement, "entry"))
            {
                foreach (var cambio in Arreglo(entrada, "changes"))
                {
                    LeerCambio(cambio, resultado);
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            // Sólo el tipo de la excepción: ni el cuerpo ni el mensaje (que podría citar el contenido) llegan al log.
            log?.LogWarning("Notificación de WhatsApp con JSON mal formado ({Excepcion}); se descarta.", ex.GetType().Name);
            return [];
        }

        return resultado;
    }

    private static void LeerCambio(JsonElement cambio, List<MensajeRecibidoWhatsApp> resultado)
    {
        if (!Objeto(cambio, "value", out var valor))
        {
            return;
        }

        string? phoneNumberId = null;
        if (Objeto(valor, "metadata", out var metadata))
        {
            phoneNumberId = Cadena(metadata, "phone_number_id");
        }

        if (string.IsNullOrEmpty(phoneNumberId))
        {
            return;
        }

        foreach (var mensaje in Arreglo(valor, "messages"))
        {
            var id = Cadena(mensaje, "id");
            var waId = Cadena(mensaje, "from");
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(waId) || !LeerFecha(mensaje, out var fecha))
            {
                continue;
            }

            var (tipo, texto, idRespuesta) = LeerContenido(mensaje);
            resultado.Add(new MensajeRecibidoWhatsApp(id, phoneNumberId, waId, fecha, tipo, texto, idRespuesta));
        }
    }

    private static (TipoMensajeEntrante, string?, string?) LeerContenido(JsonElement mensaje)
    {
        switch (Cadena(mensaje, "type"))
        {
            case "text" when Objeto(mensaje, "text", out var texto):
                return (TipoMensajeEntrante.Texto, Cadena(texto, "body"), null);
            case "interactive" when Objeto(mensaje, "interactive", out var interactivo):
                if (Objeto(interactivo, "list_reply", out var lista) && Cadena(lista, "id") is { Length: > 0 } idLista)
                {
                    return (TipoMensajeEntrante.RespuestaLista, null, idLista);
                }

                if (Objeto(interactivo, "button_reply", out var boton) && Cadena(boton, "id") is { Length: > 0 } idBoton)
                {
                    return (TipoMensajeEntrante.RespuestaBoton, null, idBoton);
                }

                return (TipoMensajeEntrante.Otro, null, null);
            default:
                return (TipoMensajeEntrante.Otro, null, null);
        }
    }

    private static bool LeerFecha(JsonElement mensaje, out DateTimeOffset fecha)
    {
        fecha = default;
        if (!mensaje.TryGetProperty("timestamp", out var valor))
        {
            return false;
        }

        long segundos;
        if (valor.ValueKind == JsonValueKind.String)
        {
            if (!long.TryParse(valor.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out segundos))
            {
                return false;
            }
        }
        else if (valor.ValueKind != JsonValueKind.Number || !valor.TryGetInt64(out segundos))
        {
            return false;
        }

        if (segundos is < 0 or > 253402300799)
        {
            return false;
        }

        fecha = DateTimeOffset.FromUnixTimeSeconds(segundos);
        return true;
    }

    private static IEnumerable<JsonElement> Arreglo(JsonElement padre, string nombre) =>
        padre.ValueKind == JsonValueKind.Object
        && padre.TryGetProperty(nombre, out var valor)
        && valor.ValueKind == JsonValueKind.Array
            ? valor.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object)
            : [];

    private static bool Objeto(JsonElement padre, string nombre, out JsonElement objeto)
    {
        objeto = default;
        return padre.ValueKind == JsonValueKind.Object
               && padre.TryGetProperty(nombre, out objeto)
               && objeto.ValueKind == JsonValueKind.Object;
    }

    private static string? Cadena(JsonElement padre, string nombre) =>
        padre.ValueKind == JsonValueKind.Object
        && padre.TryGetProperty(nombre, out var valor)
        && valor.ValueKind == JsonValueKind.String
            ? valor.GetString()
            : null;
}
