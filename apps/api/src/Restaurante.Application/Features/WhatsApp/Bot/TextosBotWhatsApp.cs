using Restaurante.Application.Features.Impresion.Tickets;

namespace Restaurante.Application.Features.WhatsApp.Bot;

/// <summary>Textos fijos del bot de WhatsApp (US-01).</summary>
public static class TextosBotWhatsApp
{
    public const string BotonCategorias = "Ver categorías";
    public const string BotonPlatillos = "Ver platillos";
    public const string BotonAgregar = "Agregar";
    public const string NoSePuedePedir = "Este platillo aún no se puede pedir por WhatsApp.";
    public const string CuerpoBotonesDetalle = "¿Qué quieres hacer?";
    /// <summary>Ayuda (024/RF-21: reemplaza la de la 023/RF-13).</summary>
    public const string Ayuda =
        "No entendí tu mensaje. Escribe MENÚ para ver el menú, CARRITO para ver tu carrito, CANCELAR para vaciarlo o BAJA para dejar de recibir avisos.";
    public const string Inactiva = "Esta sucursal no está recibiendo pedidos por ahora.";
    public const string NoDisponible = "Eso ya no está disponible.";
    public const string Baja =
        "Listo, ya no te enviaremos avisos de esta sucursal. Si vuelves a escribirnos para hacer un pedido, los reactivaremos.";

    public const string CuerpoCategorias = "Elige una categoría para ver sus platillos.";

    /// <summary>Cuando ninguna categoría tiene platillos a la venta (WhatsApp rechaza listas vacías).</summary>
    public const string SinPlatillos = "Por ahora no tenemos platillos disponibles.";

    public static string BienvenidaSinMenu(string restaurante, string sucursal, string urlAviso) =>
        $"¡Hola! Bienvenido a {restaurante} · {sucursal}.\nConsulta nuestro Aviso de Privacidad: {urlAviso}\n{SinPlatillos}";

    public static string Bienvenida(string restaurante, string sucursal, string urlAviso) =>
        $"¡Hola! Bienvenido a {restaurante} · {sucursal}.\nConsulta nuestro Aviso de Privacidad: {urlAviso}\nElige una categoría para ver sus platillos.";

    public static string CuerpoPlatillos(string categoria) => $"{categoria}: elige un platillo.";

    public const string CuerpoTamanos = "¿Qué tamaño quieres?";
    public const string BotonTamanos = "Ver tamaños";
    public const string PreguntaCantidad = "¿Cuántos quieres? Toca un botón o escribe un número del 1 al 99.";
    public const string CantidadInvalida = "Escribe un número del 1 al 99.";
    public const string TopeLineas =
        "Tu carrito ya tiene 20 platillos distintos, que es el máximo. Escribe CANCELAR si quieres vaciarlo.";
    public const string BotonAgregarMas = "Agregar más";
    public const string BotonVerCarrito = "Ver carrito";
    public const string BotonTerminar = "Terminar pedido";
    public const string CarritoVacio = "Tu carrito está vacío.";
    public const string Cancelado = "Listo, vacié tu carrito.";
    public const string CierreProximo = "El cierre de pedidos por WhatsApp estará disponible muy pronto.";

    public static string TopePorLinea(int actual) =>
        $"No puedes llevar más de 99 de un mismo platillo. Ya tienes {actual} en tu carrito.";

    public static string Articulos(int n) => n == 1 ? "1 artículo" : $"{n} artículos";

    /// <summary>Resumen del carrito (024/RF-13): una línea por platillo y el total de lo que sigue a la venta.</summary>
    public static string Resumen(VistaCarrito vista)
    {
        var lineas = vista.Lineas.Select(l =>
            $"{l.Cantidad}x {l.Descripcion} · {(l.Subtotal is { } s ? FormatoMonto.Formatear(s) : "ya no disponible")}");
        return $"🛒 Tu carrito:\n{string.Join('\n', lineas)}\nTotal: {FormatoMonto.Formatear(vista.Total)}";
    }

    public static string Confirmacion(int cantidad, string platillo, VistaCarrito vista) =>
        $"{cantidad}x {platillo} agregado. Tu carrito: {Articulos(vista.Articulos)} · {FormatoMonto.Formatear(vista.Total)}";

    public static string Recordatorio(VistaCarrito vista) =>
        $"Tienes {Articulos(vista.Articulos)} en tu carrito ({FormatoMonto.Formatear(vista.Total)}).";
}
