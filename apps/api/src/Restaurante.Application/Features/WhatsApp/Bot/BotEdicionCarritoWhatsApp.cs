using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Features.WhatsApp.Bot;

/// <summary>
/// Edición del carrito desde el chat (027): lista de líneas, detalle de una línea, quitar y cambiar la
/// cantidad. Los métodos no guardan (lo hace quien llama) y nunca registran teléfonos, textos ni contenido.
/// </summary>
public sealed class BotEdicionCarritoWhatsApp(
    ICarritoWhatsAppRepository carritos,
    ResumenCarritoWhatsApp resumen,
    BotCarritoWhatsApp bot,
    IMensajeroWhatsApp mensajero,
    IReloj reloj)
{
    /// <summary>«Editar carrito» y «Ver más»/«Volver al inicio» (027/RF-03, RF-04, RF-13): la lista de líneas de la página.</summary>
    public async Task MostrarLineasAsync(MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp menu, int pagina, CancellationToken ct)
    {
        var contexto = await BuscarAsync(mensaje, menu, ct);
        if (contexto is null)
        {
            await bot.EnviarResumenAsync(mensaje, menu, null, ct);
            return;
        }

        var filas = PaginadorListasWhatsApp.Lineas(
            contexto.Vista.Lineas
                .Select(l => (l.LineaId, TextosBotWhatsApp.TituloLinea(l), (string?)TextosBotWhatsApp.DescripcionLinea(l)))
                .ToList(),
            pagina);
        await EnviarAsync(
            mensaje,
            new MensajeSalienteWhatsApp.Lista(
                TextosBotWhatsApp.CuerpoLineas,
                TextoWhatsApp.Recortar(TextosBotWhatsApp.BotonLineas, TextoWhatsApp.LimiteBotonLista),
                filas),
            ct);
    }

    /// <summary>Línea tocada (027/RF-05, RF-12, RF-16): su detalle con Quitar · Cambiar cantidad · Volver al carrito.</summary>
    public async Task MostrarLineaAsync(MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp menu, Guid lineaId, CancellationToken ct)
    {
        var encontrada = await BuscarLineaAsync(mensaje, menu, lineaId, ct);
        if (encontrada is null)
        {
            return;
        }

        await EnviarAsync(
            mensaje,
            new MensajeSalienteWhatsApp.Botones(
                TextosBotWhatsApp.DetalleLinea(encontrada.Linea),
                [
                    new BotonRespuesta(PaginadorListasWhatsApp.IdQuitarLinea(lineaId), TextosBotWhatsApp.BotonQuitar),
                    new BotonRespuesta(PaginadorListasWhatsApp.IdCambiarCantidadLinea(lineaId), TextosBotWhatsApp.BotonCambiarCantidad),
                    new BotonRespuesta(PaginadorListasWhatsApp.IdVerCarrito, TextosBotWhatsApp.BotonVolverAlCarrito),
                ]),
            ct);
    }

    /// <summary>
    /// «Quitar» (027/RF-06, RF-12, RF-14, RF-16): quita la línea y responde el aviso y el resumen; un segundo toque
    /// (la línea ya no está) responde «Esa línea ya no está en tu carrito.» sin error.
    /// </summary>
    public async Task QuitarAsync(MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp menu, Guid lineaId, CancellationToken ct)
    {
        var encontrada = await BuscarLineaAsync(mensaje, menu, lineaId, ct);
        if (encontrada is null)
        {
            return;
        }

        var quitada = encontrada.Carrito.QuitarLinea(lineaId, mensaje.IdWhatsApp, reloj.Ahora);
        await bot.EnviarResumenAsync(
            mensaje, menu, quitada ? TextosBotWhatsApp.LineaQuitada(encontrada.Linea.Descripcion) : TextosBotWhatsApp.LineaYaNoEsta, ct);
    }

    /// <summary>«Sí, quitar» (027/RF-09): igual que <see cref="QuitarAsync"/>.</summary>
    public Task ConfirmarQuitarAsync(MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp menu, Guid lineaId, CancellationToken ct) =>
        QuitarAsync(mensaje, menu, lineaId, ct);

    /// <summary>«Cambiar cantidad» (027/RF-07): pregunta la cantidad y queda esperando esa línea.</summary>
    public async Task PedirCantidadAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, VistaMenuWhatsApp menu, Guid lineaId, CancellationToken ct)
    {
        var encontrada = await BuscarLineaAsync(mensaje, menu, lineaId, ct);
        if (encontrada is null)
        {
            return;
        }

        conversacion.EsperarCantidadDeLinea(lineaId);
        await EnviarAsync(
            mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.PreguntaCantidadLinea(encontrada.Linea.Cantidad)), ct);
    }

    /// <summary>
    /// Mensaje recibido mientras se espera la cantidad de una línea (027/RF-08 a RF-10, RF-12, RF-13): 1–99 cambia la
    /// cantidad, 0 pide confirmar y cualquier otra cosa repite la pregunta y sigue esperando.
    /// </summary>
    public async Task RecibirCantidadAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, VistaMenuWhatsApp menu, Guid lineaId,
        IntencionCliente intencion, CancellationToken ct)
    {
        var encontrada = await BuscarLineaAsync(mensaje, menu, lineaId, ct);
        if (encontrada is null)
        {
            return;
        }

        var descripcion = encontrada.Linea.Descripcion;
        switch (intencion)
        {
            case IntencionCliente.Cantidad { Valor: 0 }:
                conversacion.DejarDeEsperar();
                await EnviarAsync(
                    mensaje,
                    new MensajeSalienteWhatsApp.Botones(
                        TextosBotWhatsApp.ConfirmarQuitar(descripcion),
                        [
                            new BotonRespuesta(PaginadorListasWhatsApp.IdConfirmarQuitarLinea(lineaId), TextosBotWhatsApp.BotonSiQuitar),
                            new BotonRespuesta(PaginadorListasWhatsApp.IdVerCarrito, TextosBotWhatsApp.BotonNoQuitar),
                        ]),
                    ct);
                break;
            case IntencionCliente.Cantidad { Valor: >= 1 and <= CarritoWhatsApp.MaximoPorLinea } c:
                var resultado = encontrada.Carrito.CambiarCantidad(lineaId, c.Valor, mensaje.IdWhatsApp, reloj.Ahora);
                await bot.EnviarResumenAsync(
                    mensaje,
                    menu,
                    resultado == ResultadoCambiarCantidad.LineaNoEncontrada
                        ? TextosBotWhatsApp.LineaYaNoEsta
                        : TextosBotWhatsApp.CantidadCambiada(c.Valor, descripcion),
                    ct);
                break;
            default:
                conversacion.EsperarCantidadDeLinea(lineaId);
                await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.CantidadLineaInvalida), ct);
                break;
        }
    }

    /// <summary>Carrito vigente con su vista y la línea pedida.</summary>
    private sealed record LineaEncontrada(CarritoWhatsApp Carrito, VistaCarrito Vista, LineaVista Linea);

    /// <summary>Carrito vigente con su vista.</summary>
    private sealed record ContextoEdicion(CarritoWhatsApp Carrito, VistaCarrito Vista);

    /// <summary>
    /// Regla de búsqueda (027/RF-12, RF-13): sin carrito, caducado o sin líneas que mostrar, <c>null</c> (quien llama
    /// responde «Tu carrito está vacío.»). Un carrito caducado no se borra aquí: lo purga el proceso periódico.
    /// </summary>
    private async Task<ContextoEdicion?> BuscarAsync(MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp menu, CancellationToken ct)
    {
        var carrito = await carritos.ObtenerAsync(mensaje.Telefono, ct);
        if (carrito is null || !carrito.EstaVigente(reloj.Ahora))
        {
            return null;
        }

        var vista = await resumen.CalcularAsync(carrito, menu, ct);
        return vista.Lineas.Count == 0 ? null : new ContextoEdicion(carrito, vista);
    }

    /// <summary>
    /// Busca la línea (027/RF-12); si ya no está, responde «Esa línea ya no está en tu carrito.» + resumen o, si no hay
    /// carrito vigente con líneas, ese aviso + «Tu carrito está vacío.» + categorías. En ambos casos devuelve <c>null</c>.
    /// Sólo «Editar carrito» (RF-13) responde «Tu carrito está vacío.» sin el aviso.
    /// </summary>
    private async Task<LineaEncontrada?> BuscarLineaAsync(
        MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp menu, Guid lineaId, CancellationToken ct)
    {
        var contexto = await BuscarAsync(mensaje, menu, ct);
        if (contexto is null)
        {
            // RF-12: el aviso va primero; sin nada que mostrar, EnviarResumenAsync sigue con «Tu carrito está vacío.».
            await bot.EnviarResumenAsync(mensaje, menu, TextosBotWhatsApp.LineaYaNoEsta, ct);
            return null;
        }

        var linea = contexto.Vista.Lineas.FirstOrDefault(l => l.LineaId == lineaId);
        if (linea is null)
        {
            await bot.EnviarResumenAsync(mensaje, menu, TextosBotWhatsApp.LineaYaNoEsta, ct);
            return null;
        }

        return new LineaEncontrada(contexto.Carrito, contexto.Vista, linea);
    }

    private Task EnviarAsync(MensajeEntranteWhatsApp mensaje, MensajeSalienteWhatsApp respuesta, CancellationToken ct) =>
        mensajero.EnviarAsync(mensaje.RestauranteId, mensaje.SucursalId, mensaje.Telefono, respuesta, ct);
}
