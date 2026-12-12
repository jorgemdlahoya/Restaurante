using Restaurante.Application.Features.WhatsApp.Mensajes;

namespace Restaurante.Application.Features.WhatsApp.Bot;

/// <summary>Armado compartido de la lista de categorías (023 y 024).</summary>
public static class ListaCategoriasWhatsApp
{
    public static MensajeSalienteWhatsApp.Lista Armar(VistaMenuWhatsApp vista, int pagina, string cuerpo)
    {
        var items = vista.Categorias
            .Select(c => (c.Id, Titulo: TextoWhatsApp.TituloFila(c.Nombre, c.NombreCorto), Descripcion: (string?)null))
            .ToList();
        return new MensajeSalienteWhatsApp.Lista(
            cuerpo,
            TextoWhatsApp.Recortar(TextosBotWhatsApp.BotonCategorias, TextoWhatsApp.LimiteBotonLista),
            PaginadorListasWhatsApp.Categorias(items, pagina));
    }

    /// <summary>La lista de categorías, o el aviso de que no hay platillos si el menú está vacío.</summary>
    public static MensajeSalienteWhatsApp Mensaje(VistaMenuWhatsApp vista, int pagina) =>
        vista.Categorias.Count == 0
            ? new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.SinPlatillos)
            : Armar(vista, pagina, TextosBotWhatsApp.CuerpoCategorias);
}
