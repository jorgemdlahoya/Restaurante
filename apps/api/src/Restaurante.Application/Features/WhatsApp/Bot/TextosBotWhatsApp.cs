using Restaurante.Application.Features.Impresion.Tickets;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.WhatsApp.Bot;

/// <summary>Textos fijos del bot de WhatsApp (US-01).</summary>
public static class TextosBotWhatsApp
{
    public const string BotonCategorias = "Ver categorías";
    public const string BotonPlatillos = "Ver platillos";
    public const string BotonAgregar = "Agregar";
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
    public const string BotonOpciones = "Ver opciones";
    public const string EleccionTerminada = "Esa elección ya terminó. Vuelve a tocar «Agregar» en el platillo.";

    /// <summary>Cuerpo de la lista de un grupo (026/RF-04, RF-05): «Guisos: Elige 2» y, si hay elegidas, «Llevas 1: Tinga».</summary>
    public static string CuerpoGrupo(string grupo, int minimo, int maximo, IReadOnlyList<string> elegidas)
    {
        var cuerpo = $"{grupo}: {ReglaGrupoWhatsApp.Texto(minimo, maximo)}";
        return elegidas.Count == 0 ? cuerpo : $"{cuerpo}\nLlevas {elegidas.Count}: {string.Join(", ", elegidas)}";
    }

    public const string CantidadInvalida = "Escribe un número del 1 al 99.";
    public const string TopeLineas =
        "Tu carrito ya tiene 20 platillos distintos, que es el máximo. Escribe CANCELAR si quieres vaciarlo.";
    public const string BotonAgregarMas = "Agregar más";
    public const string BotonVerCarrito = "Ver carrito";
    public const string BotonTerminar = "Terminar pedido";
    public const string BotonEditarCarrito = "Editar carrito";
    public const string CarritoVacio = "Tu carrito está vacío.";
    public const string Cancelado = "Listo, vacié tu carrito.";

    // ---- Edición del carrito (027) ----

    public const string CuerpoLineas = "¿Qué platillo quieres cambiar?";
    public const string BotonLineas = "Elegir platillo";
    public const string BotonQuitar = "Quitar";
    public const string BotonCambiarCantidad = "Cambiar cantidad";
    public const string BotonVolverAlCarrito = "Volver al carrito";
    public const string CantidadLineaInvalida = "Escribe un número del 0 al 99.";
    public const string LineaYaNoEsta = "Esa línea ya no está en tu carrito.";
    public const string BotonSiQuitar = "Sí, quitar";
    public const string BotonNoQuitar = "No";

    private const string YaNoDisponible = "ya no disponible";

    public static string TituloLinea(LineaVista linea) =>
        TextoWhatsApp.Recortar($"{linea.Cantidad}x {linea.Descripcion}", TextoWhatsApp.LimiteTitulo);

    public static string DescripcionLinea(LineaVista linea) =>
        TextoWhatsApp.Recortar(
            (linea.Subtotal is { } s ? FormatoMonto.Formatear(s) : YaNoDisponible)
            + (linea.Opciones.Count > 0 ? " · " + string.Join(", ", linea.Opciones) : string.Empty),
            TextoWhatsApp.LimiteDescripcion);

    public static string DetalleLinea(LineaVista linea) =>
        $"{linea.Cantidad}x {linea.Descripcion} · {(linea.Subtotal is { } s ? FormatoMonto.Formatear(s) : YaNoDisponible)}"
        + string.Concat(linea.Opciones.Select(o => $"\n   + {o}"))
        + $"\n\n{CuerpoBotonesDetalle}";

    public static string LineaQuitada(string platillo) => $"Quitamos {platillo} de tu carrito.";

    public static string PreguntaCantidadLinea(int cantidad) =>
        $"Llevas {cantidad}. ¿Cuántos quieres? Escribe un número del 0 al 99; con 0 lo quitas.";

    public static string CantidadCambiada(int cantidad, string platillo) => $"Listo: {cantidad}x {platillo}.";

    public static string ConfirmarQuitar(string platillo) => $"¿Quitar {platillo} de tu carrito?";

    // ---- Cierre del pedido (025) ----

    public const string PeticionNombre = "Para identificar tu pedido al recogerlo, por favor escribe tu nombre.";
    public const string NombreInvalido = "Escribe tu nombre con letras, de 3 a 80 caracteres.";
    public const string BotonConfirmar = "Confirmar pedido";
    public const string NoVigente = "Ese resumen ya no está vigente.";
    public const string SinAviso = "Por ahora no podemos recibir pedidos por WhatsApp. Escríbenos más tarde.";
    public const string Limite = "Ya hiciste varios pedidos en la última hora. Si necesitas algo más, llama a la sucursal.";
    public const string CarritoQuedoVacio = "Tu carrito quedó vacío.";

    public static string BotonUsarNombre(string nombre) =>
        TextoWhatsApp.Recortar($"Usar {nombre}", TextoWhatsApp.LimiteTituloBoton);

    /// <summary>Sólo la frase de «Quitamos…», sin la petición del nombre (para el resumen final).</summary>
    public static string QuitamosSolo(IReadOnlyList<string> platillos) =>
        $"Quitamos de tu carrito lo que ya no está disponible: {string.Join(", ", platillos)}.";

    public static string Quitamos(IReadOnlyList<string> platillos) =>
        $"Quitamos de tu carrito lo que ya no está disponible: {string.Join(", ", platillos)}.\n\n{PeticionNombre}";

    public static string ResumenFinal(string sucursal, VistaCarrito vista, string nombre, string urlAviso)
    {
        var lineas = vista.Lineas.Select(l =>
            $"{l.Cantidad}x {l.Descripcion} · {FormatoMonto.Formatear(l.Subtotal ?? 0m)}"
            + string.Concat(l.Opciones.Select(o => $"\n   + {o}")));
        return $"🧾 Tu pedido en {sucursal}:\n{string.Join('\n', lineas)}\n" +
               $"Total: {FormatoMonto.Formatear(vista.Total)}\nIVA incluido: {FormatoMonto.Formatear(FormatoMonto.IvaIncluido(vista.Total))}\n" +
               $"Pago al recoger en caja.\nA nombre de: {nombre}\nAl confirmar aceptas nuestro Aviso de Privacidad: {urlAviso}";
    }

    /// <summary>Línea del ticket: la variante sólo se muestra si no está vacía ni es la regular (regla de <c>GeneradorTicket</c>).</summary>
    public static string LineaTicket(LineaPedido linea)
    {
        var nombre = string.IsNullOrWhiteSpace(linea.NombreVariante) || linea.NombreVariante == Variante.NombreRegular
            ? linea.NombrePlatillo
            : $"{linea.NombrePlatillo} ({linea.NombreVariante})";
        return $"{linea.Cantidad}x {nombre} · {FormatoMonto.Formatear(linea.Subtotal)}"
               + string.Concat(linea.Opciones.OrderBy(o => o.Orden).Select(o => $"\n   + {o.NombreOpcion}"));
    }

    public static string Ticket(Pedido pedido)
    {
        var lineas = pedido.Lineas.OrderBy(l => l.Orden).Select(LineaTicket);
        return $"✅ Pedido #{pedido.Numero} confirmado\nA nombre de: {pedido.NombreCliente}\n{string.Join('\n', lineas)}\n" +
               $"Total: {FormatoMonto.Formatear(pedido.Total)}\nIVA incluido: {FormatoMonto.Formatear(FormatoMonto.IvaIncluido(pedido.Total))}\n" +
               "Pago al recoger en caja.\nTe avisaremos por aquí cuando esté listo para recoger.";
    }

    public static string CambioQuitado(string platillo) => $"{platillo}: ya no está disponible, lo quitamos.";

    public static string CambioPrecio(string platillo, decimal nuevo, decimal anterior) =>
        $"{platillo}: ahora {FormatoMonto.Formatear(nuevo)} (antes {FormatoMonto.Formatear(anterior)}).";

    public static string TuPedidoCambio(IReadOnlyList<string> lineas, bool vacio)
    {
        var texto = $"Tu pedido cambió:\n{string.Join('\n', lineas)}";
        return vacio ? $"{texto}\n\n{CarritoQuedoVacio}" : texto;
    }

    public static string TopePorLinea(int actual) =>
        $"No puedes llevar más de 99 de un mismo platillo. Ya tienes {actual} en tu carrito.";

    public static string Articulos(int n) => n == 1 ? "1 artículo" : $"{n} artículos";

    /// <summary>Resumen del carrito (024/RF-13): una línea por platillo y el total de lo que sigue a la venta.</summary>
    public static string Resumen(VistaCarrito vista)
    {
        var lineas = vista.Lineas.Select(l =>
            $"{l.Cantidad}x {l.Descripcion} · {(l.Subtotal is { } s ? FormatoMonto.Formatear(s) : "ya no disponible")}"
            + string.Concat(l.Opciones.Select(o => $"\n   + {o}")));
        return $"🛒 Tu carrito:\n{string.Join('\n', lineas)}\nTotal: {FormatoMonto.Formatear(vista.Total)}";
    }

    public static string Confirmacion(int cantidad, string platillo, VistaCarrito vista) =>
        $"{cantidad}x {platillo} agregado. Tu carrito: {Articulos(vista.Articulos)} · {FormatoMonto.Formatear(vista.Total)}";

    public static string Recordatorio(VistaCarrito vista) =>
        $"Tienes {Articulos(vista.Articulos)} en tu carrito ({FormatoMonto.Formatear(vista.Total)}).";
}
