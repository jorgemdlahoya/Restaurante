using System.Globalization;

namespace Restaurante.Application.Features.WhatsApp.Mensajes;

/// <summary>Lo que el cliente eligió en una lista, leído del id de la fila.</summary>
public abstract record SeleccionLista
{
    public sealed record Categoria(Guid Id) : SeleccionLista;

    public sealed record PaginaCategorias(int Pagina) : SeleccionLista;

    public sealed record Platillo(Guid Id) : SeleccionLista;

    public sealed record PaginaPlatillos(Guid CategoriaId, int Pagina) : SeleccionLista;

    public sealed record VolverCategorias : SeleccionLista;

    public sealed record Agregar(Guid PlatilloId) : SeleccionLista;

    public sealed record Variante(Guid VarianteId) : SeleccionLista;

    public sealed record CantidadElegida(Guid VarianteId, int Cantidad) : SeleccionLista;

    public sealed record VerCarrito : SeleccionLista;

    public sealed record Terminar : SeleccionLista;

    public sealed record UsarNombre : SeleccionLista;

    public sealed record Confirmar(Guid CarritoId, int Version) : SeleccionLista;

    public sealed record Opcion(Guid OpcionId) : SeleccionLista;

    /// <summary>«✅ Listo» o «Ninguno» de la lista del grupo <paramref name="GrupoId"/>.</summary>
    public sealed record Listo(Guid GrupoId) : SeleccionLista;

    public sealed record VolverAElegir(Guid GrupoId) : SeleccionLista;

    public sealed record PaginaOpciones(Guid GrupoId, int Pagina) : SeleccionLista;

    public sealed record EditarCarrito : SeleccionLista;

    public sealed record PaginaLineas(int Pagina) : SeleccionLista;

    public sealed record Linea(Guid LineaId) : SeleccionLista;

    public sealed record QuitarLinea(Guid LineaId) : SeleccionLista;

    public sealed record CambiarCantidadLinea(Guid LineaId) : SeleccionLista;

    public sealed record ConfirmarQuitarLinea(Guid LineaId) : SeleccionLista;
}

/// <summary>Reparte categorías y platillos en listas de a lo más 10 filas, con filas de navegación.</summary>
public static class PaginadorListasWhatsApp
{
    public const string TituloVerMas = "Ver más ▸";
    public const string TituloVolverInicio = "⬅ Volver al inicio";
    public const string TituloVolverCategorias = "⬅ Volver a categorías";

    public const string IdVerCarrito = "carrito";
    public const string IdTerminar = "terminar";
    public const string IdUsarNombre = "usar-nombre";
    public const string IdEditarCarrito = "editar";
    public const string TituloListo = "✅ Listo";
    public const string TituloNinguno = "Ninguno";
    public const string TituloRehacer = "↩️ Volver a elegir";

    private const int MaximoFilas = 10;
    private const int ConVerMas = 9;
    private const int ConVerMasYVolver = 8;

    public static IReadOnlyList<FilaLista> Categorias(
        IReadOnlyList<(Guid Id, string Titulo, string? Descripcion)> categorias, int pagina)
    {
        var paginas = Repartir(categorias.Count, volverEnPrimera: false);
        var numero = Math.Clamp(pagina, 1, paginas.Count);
        var (inicio, cantidad, verMas, volver) = paginas[numero - 1];

        var filas = Items(categorias, inicio, cantidad, "cat");
        if (verMas)
        {
            filas.Add(new FilaLista($"cats:{numero + 1}", TituloVerMas, null));
        }

        if (volver)
        {
            filas.Add(new FilaLista("cats:1", TituloVolverInicio, null));
        }

        return filas;
    }

    /// <summary>Filas de la lista de líneas del carrito (027): se reparte como las categorías.</summary>
    public static IReadOnlyList<FilaLista> Lineas(
        IReadOnlyList<(Guid Id, string Titulo, string? Descripcion)> lineas, int pagina)
    {
        var paginas = Repartir(lineas.Count, volverEnPrimera: false);
        var numero = Math.Clamp(pagina, 1, paginas.Count);
        var (inicio, cantidad, verMas, volver) = paginas[numero - 1];

        var filas = Items(lineas, inicio, cantidad, "edl");
        if (verMas)
        {
            filas.Add(new FilaLista(IdPaginaLineas(numero + 1), TituloVerMas, null));
        }

        if (volver)
        {
            filas.Add(new FilaLista(IdPaginaLineas(1), TituloVolverInicio, null));
        }

        return filas;
    }

    public static IReadOnlyList<FilaLista> Platillos(
        Guid categoriaId, IReadOnlyList<(Guid Id, string Titulo, string? Descripcion)> platillos, int pagina)
    {
        var paginas = Repartir(platillos.Count, volverEnPrimera: true);
        var numero = Math.Clamp(pagina, 1, paginas.Count);
        var (inicio, cantidad, verMas, volver) = paginas[numero - 1];

        var filas = Items(platillos, inicio, cantidad, "pla");
        if (verMas)
        {
            filas.Add(new FilaLista($"plas:{categoriaId:N}:{numero + 1}", TituloVerMas, null));
        }

        if (volver)
        {
            filas.Add(new FilaLista("volver:cats", TituloVolverCategorias, null));
        }

        return filas;
    }

    /// <summary>
    /// Filas de la lista de un grupo de opciones: las opciones, «✅ Listo» o «Ninguno», «↩️ Volver a elegir», y la
    /// navegación. Las filas de control van en todas las páginas y llevan el <paramref name="grupoId"/> de la lista
    /// (026/RF-10: un toque de una lista anterior no actúa sobre el grupo en curso); las opciones ocupan el resto de las
    /// 10 filas.
    /// </summary>
    public static IReadOnlyList<FilaLista> Opciones(
        Guid grupoId, IReadOnlyList<(Guid Id, string Titulo, string? Descripcion)> opciones, bool listo, bool ninguno,
        bool rehacer, int pagina)
    {
        var controles = new List<FilaLista>(2);
        if (listo)
        {
            controles.Add(new FilaLista(IdListo(grupoId), TituloListo, null));
        }
        else if (ninguno)
        {
            controles.Add(new FilaLista(IdListo(grupoId), TituloNinguno, null));
        }

        if (rehacer)
        {
            controles.Add(new FilaLista(IdRehacer(grupoId), TituloRehacer, null));
        }

        var cupo = MaximoFilas - controles.Count;
        var paginas = new List<(int Inicio, int Cantidad, bool VerMas, bool Volver)>();
        if (opciones.Count <= cupo)
        {
            paginas.Add((0, opciones.Count, false, false));
        }
        else
        {
            var inicio = 0;
            while (true)
            {
                var volver = paginas.Count > 0;
                var restantes = opciones.Count - inicio;
                if (restantes <= cupo - 1)
                {
                    paginas.Add((inicio, restantes, false, volver));
                    break;
                }

                var tope = cupo - 1 - (volver ? 1 : 0);
                paginas.Add((inicio, tope, true, volver));
                inicio += tope;
            }
        }

        var numero = Math.Clamp(pagina, 1, paginas.Count);
        var (desde, cantidad, verMas, volverInicio) = paginas[numero - 1];

        var filas = Items(opciones, desde, cantidad, "opc");
        filas.AddRange(controles);
        if (verMas)
        {
            filas.Add(new FilaLista(IdPaginaOpciones(grupoId, numero + 1), TituloVerMas, null));
        }

        if (volverInicio)
        {
            filas.Add(new FilaLista(IdPaginaOpciones(grupoId, 1), TituloVolverInicio, null));
        }

        return filas;
    }

    public static string IdListo(Guid grupoId) => $"opc-listo:{grupoId:N}";

    public static string IdRehacer(Guid grupoId) => $"opc-rehacer:{grupoId:N}";

    public static string IdPaginaOpciones(Guid grupoId, int pagina) =>
        $"opcs:{grupoId:N}:{pagina.ToString(CultureInfo.InvariantCulture)}";

    public static string IdPaginaLineas(int pagina) => $"edls:{pagina.ToString(CultureInfo.InvariantCulture)}";

    public static string IdLinea(Guid lineaId) => $"edl:{lineaId:N}";

    public static string IdQuitarLinea(Guid lineaId) => $"qtl:{lineaId:N}";

    public static string IdCambiarCantidadLinea(Guid lineaId) => $"cql:{lineaId:N}";

    public static string IdConfirmarQuitarLinea(Guid lineaId) => $"sqt:{lineaId:N}";

    public static string IdAgregar(Guid platilloId) => $"agr:{platilloId:N}";

    public static string IdOpcion(Guid opcionId) => $"opc:{opcionId:N}";

    public static string IdVariante(Guid varianteId) => $"var:{varianteId:N}";

    public static string IdCantidad(Guid varianteId, int cantidad) =>
        $"cant:{varianteId:N}:{cantidad.ToString(CultureInfo.InvariantCulture)}";

    public static string IdConfirmar(Guid carritoId, int version) =>
        $"confirmar:{carritoId:N}:{version.ToString(CultureInfo.InvariantCulture)}";

    public static bool TryLeerId(string id, out SeleccionLista? seleccion)
    {
        seleccion = null;
        if (string.IsNullOrEmpty(id))
        {
            return false;
        }

        if (id == "volver:cats")
        {
            seleccion = new SeleccionLista.VolverCategorias();
            return true;
        }

        if (id == IdVerCarrito)
        {
            seleccion = new SeleccionLista.VerCarrito();
            return true;
        }

        if (id == IdTerminar)
        {
            seleccion = new SeleccionLista.Terminar();
            return true;
        }

        if (id == IdUsarNombre)
        {
            seleccion = new SeleccionLista.UsarNombre();
            return true;
        }

        if (id == IdEditarCarrito)
        {
            seleccion = new SeleccionLista.EditarCarrito();
            return true;
        }

        switch (id.Split(':'))
        {
            case ["edls", var n] when TryPagina(n, out var paginaLineas):
                seleccion = new SeleccionLista.PaginaLineas(paginaLineas);
                return true;
            case ["edl", var guid] when TryGuid(guid, out var linea):
                seleccion = new SeleccionLista.Linea(linea);
                return true;
            case ["qtl", var guid] when TryGuid(guid, out var quitar):
                seleccion = new SeleccionLista.QuitarLinea(quitar);
                return true;
            case ["cql", var guid] when TryGuid(guid, out var cambiar):
                seleccion = new SeleccionLista.CambiarCantidadLinea(cambiar);
                return true;
            case ["sqt", var guid] when TryGuid(guid, out var confirmarQuitar):
                seleccion = new SeleccionLista.ConfirmarQuitarLinea(confirmarQuitar);
                return true;
            case ["opc", var guid] when TryGuid(guid, out var opcion):
                seleccion = new SeleccionLista.Opcion(opcion);
                return true;
            case ["opc-listo", var guid] when TryGuid(guid, out var grupoListo):
                seleccion = new SeleccionLista.Listo(grupoListo);
                return true;
            case ["opc-rehacer", var guid] when TryGuid(guid, out var grupoRehacer):
                seleccion = new SeleccionLista.VolverAElegir(grupoRehacer);
                return true;
            case ["opcs", var guid, var n] when TryGuid(guid, out var grupoPagina) && TryPagina(n, out var paginaOpciones):
                seleccion = new SeleccionLista.PaginaOpciones(grupoPagina, paginaOpciones);
                return true;
            case ["cat", var guid] when TryGuid(guid, out var cat):
                seleccion = new SeleccionLista.Categoria(cat);
                return true;
            case ["pla", var guid] when TryGuid(guid, out var pla):
                seleccion = new SeleccionLista.Platillo(pla);
                return true;
            case ["cats", var n] when TryPagina(n, out var paginaCats):
                seleccion = new SeleccionLista.PaginaCategorias(paginaCats);
                return true;
            case ["plas", var guid, var n] when TryGuid(guid, out var categoria) && TryPagina(n, out var paginaPlas):
                seleccion = new SeleccionLista.PaginaPlatillos(categoria, paginaPlas);
                return true;
            case ["agr", var guid] when TryGuid(guid, out var agr):
                seleccion = new SeleccionLista.Agregar(agr);
                return true;
            case ["var", var guid] when TryGuid(guid, out var variante):
                seleccion = new SeleccionLista.Variante(variante);
                return true;
            case ["cant", var guid, var n] when TryGuid(guid, out var elegida) && TryCantidad(n, out var cantidad):
                seleccion = new SeleccionLista.CantidadElegida(elegida, cantidad);
                return true;
            case ["confirmar", var guid, var v] when TryGuid(guid, out var carrito) && TryPagina(v, out var version):
                seleccion = new SeleccionLista.Confirmar(carrito, version);
                return true;
            default:
                return false;
        }
    }

    private static List<FilaLista> Items(
        IReadOnlyList<(Guid Id, string Titulo, string? Descripcion)> origen, int inicio, int cantidad, string prefijo)
    {
        var filas = new List<FilaLista>(MaximoFilas);
        for (var i = inicio; i < inicio + cantidad; i++)
        {
            var (id, titulo, descripcion) = origen[i];
            filas.Add(new FilaLista(
                $"{prefijo}:{id:N}",
                TextoWhatsApp.Recortar(titulo, TextoWhatsApp.LimiteTitulo),
                string.IsNullOrWhiteSpace(descripcion) ? null : TextoWhatsApp.Recortar(descripcion, TextoWhatsApp.LimiteDescripcion)));
        }

        return filas;
    }

    /// <summary>
    /// Calcula las páginas. Con <paramref name="volverEnPrimera"/> (platillos) todas llevan «Volver»; en categorías la
    /// primera no, y si todo cabe en 10 filas no hay navegación.
    /// </summary>
    private static List<(int Inicio, int Cantidad, bool VerMas, bool Volver)> Repartir(int total, bool volverEnPrimera)
    {
        var paginas = new List<(int, int, bool, bool)>();
        if (!volverEnPrimera && total <= MaximoFilas)
        {
            paginas.Add((0, total, false, false));
            return paginas;
        }

        var inicio = 0;
        var primera = true;
        while (true)
        {
            var volver = volverEnPrimera || !primera;
            var restantes = total - inicio;
            if (restantes <= ConVerMas)
            {
                paginas.Add((inicio, restantes, false, volver));
                return paginas;
            }

            var tope = volver ? ConVerMasYVolver : ConVerMas;
            paginas.Add((inicio, tope, true, volver));
            inicio += tope;
            primera = false;
        }
    }

    private static bool TryGuid(string valor, out Guid guid) =>
        Guid.TryParseExact(valor, "N", out guid) && valor == guid.ToString("N");

    private static bool TryCantidad(string valor, out int cantidad) =>
        int.TryParse(valor, NumberStyles.None, CultureInfo.InvariantCulture, out cantidad) && cantidad is >= 1 and <= 99;

    private static bool TryPagina(string valor, out int pagina) =>
        int.TryParse(valor, NumberStyles.None, CultureInfo.InvariantCulture, out pagina) && pagina >= 1;
}
