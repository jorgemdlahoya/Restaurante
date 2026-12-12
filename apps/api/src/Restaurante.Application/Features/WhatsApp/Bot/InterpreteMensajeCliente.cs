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
}

/// <summary>Interpreta el mensaje de un cliente: palabras clave exactas o la fila/botón elegido.</summary>
public static class InterpreteMensajeCliente
{
    private static readonly HashSet<string> PalabrasSaludo =
        ["hola", "buenas", "buenos dias", "buenas tardes", "buenas noches", "hey", "que tal"];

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
        var normalizado = Normalizar(texto);
        if (normalizado == "baja")
        {
            return new IntencionCliente.Baja();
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
