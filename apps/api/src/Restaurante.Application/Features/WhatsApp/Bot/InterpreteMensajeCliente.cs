using System.Globalization;
using System.Text;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Features.WhatsApp.Bot;

/// <summary>Lo que el cliente quiso decir con su mensaje.</summary>
public abstract record IntencionCliente
{
    public sealed record Baja : IntencionCliente;

    public sealed record Menu : IntencionCliente;

    public sealed record Saludo : IntencionCliente;

    public sealed record Seleccion(SeleccionLista Valor) : IntencionCliente;

    public sealed record NoReconocido : IntencionCliente;

    public sealed record Cancelar : IntencionCliente;

    public sealed record VerCarrito : IntencionCliente;

    public sealed record Terminar : IntencionCliente;

    /// <summary>Número escrito por el cliente; el rango (1–99) lo valida el bot.</summary>
    public sealed record Cantidad(int Valor) : IntencionCliente;
}

/// <summary>Interpreta el mensaje de un cliente: palabras clave exactas o la fila/botón elegido.</summary>
public static class InterpreteMensajeCliente
{
    private static readonly HashSet<string> PalabrasSaludo =
        ["hola", "buenas", "buenos dias", "buenas tardes", "buenas noches", "hey", "que tal"];

    private static readonly Dictionary<string, int> PalabrasNumero = new()
    {
        ["cero"] = 0, ["uno"] = 1, ["una"] = 1, ["dos"] = 2, ["tres"] = 3, ["cuatro"] = 4, ["cinco"] = 5,
        ["seis"] = 6, ["siete"] = 7, ["ocho"] = 8, ["nueve"] = 9, ["diez"] = 10,
    };

    public static IntencionCliente Interpretar(TipoMensajeEntrante tipo, string? texto, string? idRespuesta)
    {
        switch (tipo)
        {
            case TipoMensajeEntrante.Texto:
                return InterpretarTexto(texto);
            case TipoMensajeEntrante.RespuestaLista:
            case TipoMensajeEntrante.RespuestaBoton:
                return idRespuesta is not null && PaginadorListasWhatsApp.TryLeerId(idRespuesta, out var seleccion) && seleccion is not null
                    ? new IntencionCliente.Seleccion(seleccion)
                    : new IntencionCliente.NoReconocido();
            default:
                return new IntencionCliente.NoReconocido();
        }
    }

    private static IntencionCliente InterpretarTexto(string? texto)
    {
        // La cantidad en dígitos se lee del texto original: la normalización volvería «-1» en «1» y «2.5» en «2 5».
        var recortado = texto?.Trim() ?? string.Empty;
        if (recortado.Length is >= 1 and <= 3 && recortado.All(c => c is >= '0' and <= '9'))
        {
            return new IntencionCliente.Cantidad(int.Parse(recortado, CultureInfo.InvariantCulture));
        }

        var normalizado = Normalizar(texto);
        if (normalizado == "baja")
        {
            return new IntencionCliente.Baja();
        }

        if (normalizado == "cancelar")
        {
            return new IntencionCliente.Cancelar();
        }

        if (normalizado == "carrito")
        {
            return new IntencionCliente.VerCarrito();
        }

        if (normalizado == "terminar")
        {
            return new IntencionCliente.Terminar();
        }

        if (PalabrasNumero.TryGetValue(normalizado, out var numero))
        {
            return new IntencionCliente.Cantidad(numero);
        }

        if (normalizado is "menu" or "inicio")
        {
            return new IntencionCliente.Menu();
        }

        return PalabrasSaludo.Contains(normalizado) ? new IntencionCliente.Saludo() : new IntencionCliente.NoReconocido();
    }

    /// <summary>Minúsculas, sin diacríticos, sólo letras, dígitos y espacios (colapsados y recortados).</summary>
    private static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(texto.Length);
        foreach (var c in texto.ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
        }

        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
