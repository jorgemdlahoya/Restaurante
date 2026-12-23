using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Avisos;

namespace Restaurante.Infrastructure.WhatsApp;

/// <summary>
/// Envía cada aviso al cliente como plantilla de Meta por la Cloud API (031/RF-01 a RF-04). Sin
/// <c>PhoneNumberId</c> no llama a Meta (RF-05). Un fallo devuelve <c>false</c> y deja en el log sólo la sucursal, el
/// teléfono enmascarado, la plantilla y el código de error de Meta (RF-06, Art. 1.5).
/// </summary>
public sealed class EnviadorWhatsAppCloud(ClienteCloudApiWhatsApp cliente, ILogger<EnviadorWhatsAppCloud> logger)
    : IEnviadorWhatsApp
{
    private const string Idioma = "es_MX";

    private static readonly JsonWriterOptions OpcionesEscritura = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public async Task<bool> EnviarAsync(
        OrigenWhatsApp origen, string telefonoCliente, AvisoWhatsApp aviso, CancellationToken ct)
    {
        var plantilla = Plantilla(aviso);

        if (string.IsNullOrWhiteSpace(origen.PhoneNumberId))
        {
            RegistrarFallo(origen, telefonoCliente, plantilla, null);
            return false;
        }

        var resultado = await cliente.EnviarAsync(
            origen.PhoneNumberId, Serializar(telefonoCliente, plantilla, aviso), ct);
        if (!resultado.Exito)
        {
            RegistrarFallo(origen, telefonoCliente, plantilla, resultado.CodigoErrorMeta);
        }

        return resultado.Exito;
    }

    private void RegistrarFallo(OrigenWhatsApp origen, string telefonoCliente, string plantilla, int? codigoErrorMeta) =>
        logger.LogWarning(
            "No se pudo enviar la plantilla {Plantilla} de la sucursal {SucursalId} a {TelefonoEnmascarado} "
            + "(código de Meta: {CodigoErrorMeta})",
            plantilla, origen.SucursalId, EnviadorWhatsAppRegistro.EnmascararTelefono(telefonoCliente), codigoErrorMeta);

    private static string Plantilla(AvisoWhatsApp aviso) => aviso switch
    {
        AvisoWhatsApp.CodigoPedido => "codigo_pedido",
        AvisoWhatsApp.OrdenLista => "orden_lista",
        AvisoWhatsApp.PedidoCancelado => "pedido_cancelado",
        _ => throw new ArgumentOutOfRangeException(nameof(aviso), "Tipo de aviso no soportado."),
    };

    private static string Serializar(string telefonoCliente, string plantilla, AvisoWhatsApp aviso)
    {
        using var flujo = new MemoryStream();
        using (var json = new Utf8JsonWriter(flujo, OpcionesEscritura))
        {
            json.WriteStartObject();
            json.WriteString("messaging_product", "whatsapp");
            json.WriteString("recipient_type", "individual");
            json.WriteString("to", telefonoCliente.TrimStart('+'));
            json.WriteString("type", "template");
            json.WriteStartObject("template");
            json.WriteString("name", plantilla);
            json.WriteStartObject("language");
            json.WriteString("code", Idioma);
            json.WriteEndObject();
            json.WriteStartArray("components");
            EscribirComponentes(json, aviso);
            json.WriteEndArray();
            json.WriteEndObject();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(flujo.ToArray());
    }

    private static void EscribirComponentes(Utf8JsonWriter json, AvisoWhatsApp aviso)
    {
        switch (aviso)
        {
            case AvisoWhatsApp.CodigoPedido codigo:
                EscribirCuerpo(json, codigo.Codigo);
                EscribirBotonCopiar(json, codigo.Codigo);
                break;
            case AvisoWhatsApp.OrdenLista lista:
                EscribirCuerpo(json, LimpiadorParametrosPlantilla.Limpiar(lista.NombreCliente), Texto(lista.Numero));
                break;
            case AvisoWhatsApp.PedidoCancelado cancelado:
                EscribirCuerpo(json, Texto(cancelado.Numero), LimpiadorParametrosPlantilla.LimpiarMotivo(cancelado.Motivo));
                break;
        }
    }

    private static string Texto(int numero) => numero.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static void EscribirCuerpo(Utf8JsonWriter json, params string[] textos)
    {
        json.WriteStartObject();
        json.WriteString("type", "body");
        EscribirParametros(json, textos);
        json.WriteEndObject();
    }

    /// <summary>El botón «Copiar código» de las plantillas de autenticación recibe el código como sufijo de URL.</summary>
    private static void EscribirBotonCopiar(Utf8JsonWriter json, string codigo)
    {
        json.WriteStartObject();
        json.WriteString("type", "button");
        json.WriteString("sub_type", "url");
        json.WriteString("index", "0");
        EscribirParametros(json, codigo);
        json.WriteEndObject();
    }

    private static void EscribirParametros(Utf8JsonWriter json, params string[] textos)
    {
        json.WriteStartArray("parameters");
        foreach (var texto in textos)
        {
            json.WriteStartObject();
            json.WriteString("type", "text");
            json.WriteString("text", texto);
            json.WriteEndObject();
        }

        json.WriteEndArray();
    }
}
