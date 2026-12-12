using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Impresion.Tickets;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Features.WhatsApp.Bot;

/// <summary>
/// Agregar platillos al carrito desde el bot (024/RF-03 a RF-11, RF-17): elegir tamaño, preguntar la cantidad y
/// sumar a la línea. Los métodos no guardan (lo hace quien llama) y nunca registran teléfonos, textos ni contenido.
/// </summary>
public sealed class BotCarritoWhatsApp(
    ICarritoWhatsAppRepository carritos,
    ResumenCarritoWhatsApp resumen,
    IMensajeroWhatsApp mensajero,
    IReloj reloj)
{
    private const int MaximoFilas = 10;

    /// <summary>Botón «Agregar» del detalle: lista de tamaños, pregunta de cantidad o «no disponible».</summary>
    public async Task ElegirAgregarAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, Guid platilloId, VistaMenuWhatsApp menu, CancellationToken ct)
    {
        conversacion.DejarDeEsperar();
        var platillo = menu.Categorias.SelectMany(c => c.Platillos).FirstOrDefault(p => p.Id == platilloId);
        var pedibles = platillo is { SePuedePedir: true } ? platillo.VariantesPedibles : [];
        if (pedibles.Count == 0)
        {
            await EnviarNoDisponibleAsync(mensaje, menu, ct);
            return;
        }

        if (pedibles.Count == 1)
        {
            await PreguntarCantidadAsync(mensaje, conversacion, pedibles[0].Id, TextosBotWhatsApp.PreguntaCantidad, ct);
            return;
        }

        var filas = pedibles
            .Take(MaximoFilas)
            .Select(v => new FilaLista(
                PaginadorListasWhatsApp.IdVariante(v.Id),
                TextoWhatsApp.TituloFila(v.Nombre, null),
                TextoWhatsApp.Recortar(FormatoMonto.Formatear(v.Precio), TextoWhatsApp.LimiteDescripcion)))
            .ToList();
        await EnviarAsync(
            mensaje,
            new MensajeSalienteWhatsApp.Lista(
                TextosBotWhatsApp.CuerpoTamanos,
                TextoWhatsApp.Recortar(TextosBotWhatsApp.BotonTamanos, TextoWhatsApp.LimiteBotonLista),
                filas),
            ct);
    }

    /// <summary>Variante elegida en la lista de tamaños: pregunta la cantidad o «no disponible».</summary>
    public async Task ElegirVarianteAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, Guid varianteId, VistaMenuWhatsApp menu, CancellationToken ct)
    {
        conversacion.DejarDeEsperar();
        if (!EsPedible(menu, varianteId))
        {
            await EnviarNoDisponibleAsync(mensaje, menu, ct);
            return;
        }

        await PreguntarCantidadAsync(mensaje, conversacion, varianteId, TextosBotWhatsApp.PreguntaCantidad, ct);
    }

    /// <summary>Suma la cantidad a la variante y responde según el resultado.</summary>
    public async Task AgregarAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, Guid varianteId, int cantidad, VistaMenuWhatsApp menu,
        CancellationToken ct)
    {
        if (cantidad is < 1 or > CarritoWhatsApp.MaximoPorLinea)
        {
            await PreguntarCantidadAsync(mensaje, conversacion, varianteId, TextosBotWhatsApp.CantidadInvalida, ct);
            return;
        }

        conversacion.DejarDeEsperar();
        if (!EsPedible(menu, varianteId))
        {
            await EnviarNoDisponibleAsync(mensaje, menu, ct);
            return;
        }

        var ahora = reloj.Ahora;
        var carrito = await carritos.ObtenerAsync(mensaje.Telefono, ct);
        if (carrito is null)
        {
            carrito = CarritoWhatsApp.Crear(mensaje.RestauranteId, mensaje.SucursalId, mensaje.Telefono, ahora);
            carritos.Agregar(carrito);
        }
        else if (!carrito.EstaVigente(ahora))
        {
            carrito.Vaciar();
        }

        switch (carrito.Agregar(varianteId, cantidad, mensaje.IdWhatsApp, ahora))
        {
            case ResultadoAgregarCarrito.ExcedeMaximoPorLinea excede:
                await EnviarBotonesAsync(mensaje, TextosBotWhatsApp.TopePorLinea(excede.Actual), ct);
                return;
            case ResultadoAgregarCarrito.ExcedeMaximoLineas:
                await EnviarBotonesAsync(mensaje, TextosBotWhatsApp.TopeLineas, ct);
                return;
        }

        var vista = await resumen.CalcularAsync(carrito, menu, ct);
        var nombre = await resumen.NombreLineaAsync(varianteId, ct) ?? string.Empty;
        await EnviarBotonesAsync(mensaje, TextosBotWhatsApp.Confirmacion(cantidad, nombre, vista), ct);
    }

    /// <summary>Mientras se espera la cantidad, algo que no es cantidad (024/RF-06): re-pregunta y sigue esperando.</summary>
    public Task RepreguntarCantidadAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, Guid varianteId, CancellationToken ct) =>
        PreguntarCantidadAsync(mensaje, conversacion, varianteId, TextosBotWhatsApp.CantidadInvalida, ct);

    /// <summary>«Ver carrito» / CARRITO (024/RF-13, RF-14, RF-16): resumen y botones Agregar más · Terminar pedido.</summary>
    public async Task VerCarritoAsync(MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp menu, CancellationToken ct)
    {
        var vista = await VistaVigenteAsync(mensaje, menu, ct);
        if (vista is null)
        {
            await EnviarVacioAsync(mensaje, menu, ct);
            return;
        }

        await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.Resumen(vista)), ct);
        await EnviarAsync(
            mensaje,
            new MensajeSalienteWhatsApp.Botones(
                TextosBotWhatsApp.CuerpoBotonesDetalle,
                [
                    new BotonRespuesta("volver:cats", TextosBotWhatsApp.BotonAgregarMas),
                    new BotonRespuesta(PaginadorListasWhatsApp.IdTerminar, TextosBotWhatsApp.BotonTerminar),
                ]),
            ct);
    }

    /// <summary>
    /// «Terminar pedido» / TERMINAR (024/RF-15, RF-16): resumen con el aviso de cierre próximo y botones Agregar más ·
    /// Ver carrito; el carrito se conserva.
    /// </summary>
    public async Task TerminarAsync(MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp menu, CancellationToken ct)
    {
        var vista = await VistaVigenteAsync(mensaje, menu, ct);
        if (vista is null)
        {
            await EnviarVacioAsync(mensaje, menu, ct);
            return;
        }

        await EnviarAsync(
            mensaje,
            new MensajeSalienteWhatsApp.Texto($"{TextosBotWhatsApp.Resumen(vista)}\n\n{TextosBotWhatsApp.CierreProximo}"),
            ct);
        await EnviarAsync(
            mensaje,
            new MensajeSalienteWhatsApp.Botones(
                TextosBotWhatsApp.CuerpoBotonesDetalle,
                [
                    new BotonRespuesta("volver:cats", TextosBotWhatsApp.BotonAgregarMas),
                    new BotonRespuesta(PaginadorListasWhatsApp.IdVerCarrito, TextosBotWhatsApp.BotonVerCarrito),
                ]),
            ct);
    }

    /// <summary>CANCELAR (024/RF-19): vacía el carrito, deja de esperar la cantidad y responde con las categorías.</summary>
    public async Task CancelarAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, VistaMenuWhatsApp menu, CancellationToken ct)
    {
        conversacion.DejarDeEsperar();
        await VaciarAsync(mensaje.Telefono, ct);
        await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.Cancelado), ct);
        await EnviarCategoriasAsync(mensaje, menu, ct);
    }

    /// <summary>BAJA (024/RF-20): vacía el carrito del teléfono en la sucursal; no responde (la respuesta es la de la 023).</summary>
    public Task VaciarPorBajaAsync(MensajeEntranteWhatsApp mensaje, CancellationToken ct) => VaciarAsync(mensaje.Telefono, ct);

    /// <summary>
    /// Tras la lista de la bienvenida (024/RF-18): si el carrito está vigente y tiene artículos a la venta, el
    /// recordatorio con Ver carrito · Terminar pedido.
    /// </summary>
    public async Task EnviarRecordatorioAsync(MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp menu, CancellationToken ct)
    {
        var vista = await VistaVigenteAsync(mensaje, menu, ct);
        if (vista is not { Articulos: > 0 })
        {
            return;
        }

        await EnviarAsync(
            mensaje,
            new MensajeSalienteWhatsApp.Botones(
                TextosBotWhatsApp.Recordatorio(vista),
                [
                    new BotonRespuesta(PaginadorListasWhatsApp.IdVerCarrito, TextosBotWhatsApp.BotonVerCarrito),
                    new BotonRespuesta(PaginadorListasWhatsApp.IdTerminar, TextosBotWhatsApp.BotonTerminar),
                ]),
            ct);
    }

    /// <summary>
    /// Resumen del carrito vigente con alguna línea que mostrar, o <c>null</c> si no hay carrito, caducó o todas sus
    /// líneas ya no existen. Un carrito caducado no se borra aquí: lo trata como vacío y lo borra la purga (RF-17).
    /// </summary>
    private async Task<VistaCarrito?> VistaVigenteAsync(MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp menu, CancellationToken ct)
    {
        var carrito = await carritos.ObtenerAsync(mensaje.Telefono, ct);
        if (carrito is null || !carrito.EstaVigente(reloj.Ahora))
        {
            return null;
        }

        var vista = await resumen.CalcularAsync(carrito, menu, ct);
        return vista.Lineas.Count == 0 ? null : vista;
    }

    private async Task VaciarAsync(string telefono, CancellationToken ct)
    {
        var carrito = await carritos.ObtenerAsync(telefono, ct);
        if (carrito is not null)
        {
            carritos.Quitar(carrito);
        }
    }

    private async Task EnviarVacioAsync(MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp menu, CancellationToken ct)
    {
        await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.CarritoVacio), ct);
        await EnviarCategoriasAsync(mensaje, menu, ct);
    }

    /// <summary>Texto de cantidad escrito que no es válido y no hay variante en espera.</summary>
    public Task CantidadInvalidaAsync(MensajeEntranteWhatsApp mensaje, CancellationToken ct) =>
        EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.CantidadInvalida), ct);

    /// <summary>La lista de categorías (primera página), o el aviso de menú vacío.</summary>
    public Task EnviarCategoriasAsync(MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp menu, CancellationToken ct) =>
        EnviarAsync(mensaje, ListaCategoriasWhatsApp.Mensaje(menu, 1), ct);

    private static bool EsPedible(VistaMenuWhatsApp menu, Guid varianteId) =>
        menu.Categorias.SelectMany(c => c.Platillos)
            .Any(p => p.SePuedePedir && p.Variantes.Any(v => v.Id == varianteId && v.Pedible));

    private async Task PreguntarCantidadAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, Guid varianteId, string cuerpo, CancellationToken ct)
    {
        conversacion.EsperarCantidad(varianteId);
        var botones = Enumerable.Range(1, 3)
            .Select(n => new BotonRespuesta(PaginadorListasWhatsApp.IdCantidad(varianteId, n), n.ToString(System.Globalization.CultureInfo.InvariantCulture)))
            .ToList();
        await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Botones(cuerpo, botones), ct);
    }

    private async Task EnviarNoDisponibleAsync(MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp menu, CancellationToken ct)
    {
        await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.NoDisponible), ct);
        await EnviarCategoriasAsync(mensaje, menu, ct);
    }

    private Task EnviarBotonesAsync(MensajeEntranteWhatsApp mensaje, string cuerpo, CancellationToken ct) =>
        EnviarAsync(
            mensaje,
            new MensajeSalienteWhatsApp.Botones(
                cuerpo,
                [
                    new BotonRespuesta("volver:cats", TextosBotWhatsApp.BotonAgregarMas),
                    new BotonRespuesta(PaginadorListasWhatsApp.IdVerCarrito, TextosBotWhatsApp.BotonVerCarrito),
                    new BotonRespuesta(PaginadorListasWhatsApp.IdTerminar, TextosBotWhatsApp.BotonTerminar),
                ]),
            ct);

    private Task EnviarAsync(MensajeEntranteWhatsApp mensaje, MensajeSalienteWhatsApp respuesta, CancellationToken ct) =>
        mensajero.EnviarAsync(mensaje.RestauranteId, mensaje.SucursalId, mensaje.Telefono, respuesta, ct);
}
