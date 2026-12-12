namespace Restaurante.Application.Features.WhatsApp.Bot;

/// <summary>Textos fijos del bot de WhatsApp (US-01).</summary>
public static class TextosBotWhatsApp
{
    public const string BotonCategorias = "Ver categorías";
    public const string BotonPlatillos = "Ver platillos";
    public const string CuerpoBotonesDetalle = "¿Qué quieres hacer?";
    public const string Ayuda = "No entendí tu mensaje. Escribe MENÚ para ver el menú o BAJA para dejar de recibir avisos.";
    public const string Inactiva = "Esta sucursal no está recibiendo pedidos por ahora.";
    public const string NoDisponible = "Eso ya no está disponible.";
    public const string Baja =
        "Listo, ya no te enviaremos avisos de esta sucursal. Si vuelves a escribirnos para hacer un pedido, los reactivaremos.";

    public static string Bienvenida(string restaurante, string sucursal, string urlAviso) =>
        $"¡Hola! Bienvenido a {restaurante} · {sucursal}.\nConsulta nuestro Aviso de Privacidad: {urlAviso}\nElige una categoría para ver sus platillos.";

    public static string CuerpoPlatillos(string categoria) => $"{categoria}: elige un platillo.";
}
