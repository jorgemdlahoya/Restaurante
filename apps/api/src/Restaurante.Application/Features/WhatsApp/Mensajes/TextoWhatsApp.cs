using System.Globalization;
using System.Text;
using Restaurante.Application.Features.Impresion.Tickets;

namespace Restaurante.Application.Features.WhatsApp.Mensajes;

/// <summary>Recortes de texto a los límites de WhatsApp, sin partir grafemas (emoji, letras con acento descompuesto).</summary>
public static class TextoWhatsApp
{
    public const int LimiteTitulo = 24;
    public const int LimiteDescripcion = 72;
    public const int LimiteBotonLista = 20;
    public const int LimiteTituloBoton = 20;

    /// <summary>Recorta a <paramref name="limite"/> unidades UTF-16 (el <c>…</c> cuenta como 1) cortando entre grafemas.</summary>
    public static string Recortar(string texto, int limite)
    {
        if (texto.Length <= limite)
        {
            return texto;
        }

        var resultado = new StringBuilder();
        var elementos = StringInfo.GetTextElementEnumerator(texto);
        while (elementos.MoveNext())
        {
            var elemento = (string)elementos.Current;
            if (resultado.Length + elemento.Length > limite - 1)
            {
                break;
            }

            resultado.Append(elemento);
        }

        return resultado.Append('…').ToString();
    }

    /// <summary>Nombre corto si existe; si no, el nombre recortado a 24.</summary>
    public static string TituloFila(string nombre, string? nombreCorto) =>
        string.IsNullOrWhiteSpace(nombreCorto) ? Recortar(nombre, LimiteTitulo) : nombreCorto;

    /// <summary><c>$85.00 · descripción</c> (o <c>Desde $85.00 · …</c> con variantes), recortada a 72.</summary>
    public static string DescripcionPlatillo(decimal precio, bool desde, string? descripcion)
    {
        var monto = (desde ? "Desde " : string.Empty) + FormatoMonto.Formatear(precio);
        var texto = string.IsNullOrWhiteSpace(descripcion) ? monto : $"{monto} · {descripcion.Trim()}";
        return Recortar(texto, LimiteDescripcion);
    }
}
