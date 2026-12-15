using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Impresion.Tickets;
using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Domain.Pedidos;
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
    IReloj reloj,
    BotOpcionesWhatsApp opciones,
    ConstructorMenuOfrecido constructor)
{
    private const int MaximoFilas = 10;

    /// <summary>Botón «Agregar» del detalle: lista de tamaños, grupos de opciones, pregunta de cantidad o «no disponible».</summary>
    public async Task ElegirAgregarAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, Guid platilloId, VistaMenuWhatsApp menu, CancellationToken ct)
    {
        conversacion.DejarDeEsperar();
        var platillo = menu.Categorias.SelectMany(c => c.Platillos).FirstOrDefault(p => p.Id == platilloId);
        var variantes = platillo?.Variantes ?? [];
        if (variantes.Count == 0)
        {
            await EnviarNoDisponibleAsync(mensaje, menu, ct);
            return;
        }

        if (variantes.Count == 1)
        {
            await EmpezarOPreguntarCantidadAsync(mensaje, conversacion, variantes[0].Id, ct);
            return;
        }

        var filas = variantes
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
        if (!EstaALaVenta(menu, varianteId))
        {
            await EnviarNoDisponibleAsync(mensaje, menu, ct);
            return;
        }

        await EmpezarOPreguntarCantidadAsync(mensaje, conversacion, varianteId, ct);
    }

    /// <summary>
    /// Entrada de «cant:» y del número escrito (026/RF-07, RF-12). <paramref name="eleccion"/> es la elección que la
    /// conversación tenía al empezar el mensaje: una variante con grupos sólo se agrega si esa elección espera la
    /// cantidad de esa misma variante; si no (RF-12) se responde que la elección terminó y el carrito no cambia. Una
    /// variante sin grupos se agrega siempre (024, RNF-03). Un reintento ya aplicado sólo reenvía la confirmación. Un
    /// toque viejo de la misma variante a mitad de un grupo reenvía el grupo en curso (RF-10).
    /// </summary>
    public async Task AgregarCantidadAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, Guid varianteId, int cantidad, VistaMenuWhatsApp menu,
        EleccionWhatsApp? eleccion, CancellationToken ct)
    {
        var ofrecido = await constructor.ConstruirAsync(ct);
        var conGrupos = ofrecido.Variantes.TryGetValue(varianteId, out var variante) && TieneGrupos(variante);
        if (await YaAplicadoAsync(mensaje, ct))
        {
            await AgregarAsync(mensaje, conversacion, varianteId, [], cantidad, menu, ct);
            return;
        }

        // Con una elección esperando la cantidad de esta variante, sus opciones se validan aunque ya no haya grupos (RF-13).
        if (eleccion is { EsperandoCantidad: true } && eleccion.VarianteId == varianteId)
        {
            await AgregarAsync(mensaje, conversacion, varianteId, eleccion.Opciones, cantidad, menu, ct);
            return;
        }

        // Un toque de una lista de cantidad anterior de la misma variante, a mitad de un grupo (RF-10): reenvía el grupo
        // en curso y conserva la elección; el carrito no cambia.
        if (eleccion is { EsperandoCantidad: false } && eleccion.VarianteId == varianteId)
        {
            var resultado = await opciones.ReenviarAsync(mensaje, conversacion, eleccion, ct);
            switch (resultado)
            {
                case ResultadoOpciones.PedirCantidad pedir:
                    await PedirCantidadAsync(mensaje, conversacion, pedir.VarianteId, ct);
                    break;
                case ResultadoOpciones.NoDisponible:
                    await EnviarNoDisponibleAsync(mensaje, menu, ct);
                    break;
            }

            return;
        }

        if (!conGrupos)
        {
            await AgregarAsync(mensaje, conversacion, varianteId, [], cantidad, menu, ct);
            return;
        }

        conversacion.DejarDeEsperar();
        await EnviarEleccionTerminadaAsync(mensaje, menu, ct);
    }

    /// <summary>«Esa elección ya terminó…» y la lista de categorías (026/RF-12).</summary>
    public async Task EnviarEleccionTerminadaAsync(MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp menu, CancellationToken ct)
    {
        await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.EleccionTerminada), ct);
        await EnviarCategoriasAsync(mensaje, menu, ct);
    }

    /// <summary>
    /// Suma la cantidad a la variante con sus opciones y responde según el resultado. Las opciones se ordenan en orden
    /// canónico y la línea se valida con <see cref="ValidadorPedido"/> contra el menú de hoy (precio visto = variante
    /// más extras); si ya no vale, «Eso ya no está disponible.» y se reinicia el recorrido de grupos (026/RF-13).
    /// </summary>
    public async Task AgregarAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, Guid varianteId, IReadOnlyList<Guid> opcionIds,
        int cantidad, VistaMenuWhatsApp menu, CancellationToken ct)
    {
        if (cantidad is < 1 or > CarritoWhatsApp.MaximoPorLinea)
        {
            await PreguntarCantidadAsync(mensaje, conversacion, varianteId, TextosBotWhatsApp.CantidadInvalida, ct, opcionIds);
            return;
        }

        conversacion.DejarDeEsperar();
        if (!EstaALaVenta(menu, varianteId))
        {
            await EnviarNoDisponibleAsync(mensaje, menu, ct);
            return;
        }

        var ahora = reloj.Ahora;
        var carrito = await carritos.ObtenerAsync(mensaje.Telefono, ct);
        var reintento = carrito is not null && carrito.EstaVigente(ahora) && carrito.UltimoMensajeAplicado == mensaje.IdWhatsApp;
        var ofrecido = await constructor.ConstruirAsync(ct);
        IReadOnlyList<Guid> ordenadas = opcionIds;
        if (!reintento)
        {
            if (!ofrecido.Variantes.TryGetValue(varianteId, out var variante))
            {
                await EnviarNoDisponibleAsync(mensaje, menu, ct);
                return;
            }

            ordenadas = EnOrdenCanonico(variante, opcionIds);
            if (!LineaVale(ofrecido, variante, ordenadas, cantidad))
            {
                var reinicio = await opciones.ReiniciarAsync(mensaje, conversacion, varianteId, ct);
                switch (reinicio)
                {
                    case ResultadoOpciones.NoDisponible:
                        await EnviarNoDisponibleAsync(mensaje, menu, ct);
                        break;
                    case ResultadoOpciones.PedirCantidad:
                        await PreguntarCantidadAsync(mensaje, conversacion, varianteId, TextosBotWhatsApp.PreguntaCantidad, ct);
                        break;
                }

                return;
            }
        }

        if (carrito is null)
        {
            carrito = CarritoWhatsApp.Crear(mensaje.RestauranteId, mensaje.SucursalId, mensaje.Telefono, ahora);
            carritos.Agregar(carrito);
        }
        else if (!carrito.EstaVigente(ahora))
        {
            carrito.Vaciar();
        }

        switch (carrito.Agregar(varianteId, ordenadas, cantidad, mensaje.IdWhatsApp, ahora))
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
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, Guid varianteId, CancellationToken ct,
        EleccionWhatsApp? eleccion = null) =>
        PreguntarCantidadAsync(
            mensaje, conversacion, varianteId, TextosBotWhatsApp.CantidadInvalida, ct,
            eleccion is { EsperandoCantidad: true } && eleccion.VarianteId == varianteId ? eleccion.Opciones : []);

    /// <summary>
    /// Pregunta la cantidad al terminar los grupos (026/RF-07): conserva las opciones que
    /// <see cref="BotOpcionesWhatsApp"/> dejó en la conversación y sigue esperando la cantidad.
    /// </summary>
    public Task PedirCantidadAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, Guid varianteId, CancellationToken ct) =>
        PreguntarCantidadAsync(
            mensaje, conversacion, varianteId, TextosBotWhatsApp.PreguntaCantidad, ct, conversacion.OpcionesElegidas.ToList());

    private static bool TieneGrupos(VarianteOfrecida variante) => variante.Grupos.Any(g => g.Opciones.Count > 0);

    /// <summary>Opciones en orden canónico: grupos como los trae el menú y, dentro, el orden de sus opciones; las desconocidas al final.</summary>
    private static IReadOnlyList<Guid> EnOrdenCanonico(VarianteOfrecida variante, IReadOnlyList<Guid> opcionIds)
    {
        var orden = variante.Grupos.SelectMany(g => g.Opciones).Select(o => o.Id).ToList();
        return opcionIds.OrderBy(id => { var i = orden.IndexOf(id); return i < 0 ? int.MaxValue : i; }).ToList();
    }

    /// <summary>La línea vale si <see cref="ValidadorPedido"/> la acepta con el precio calculado (variante + extras) como precio visto.</summary>
    private static bool LineaVale(MenuOfrecido ofrecido, VarianteOfrecida variante, IReadOnlyList<Guid> opcionIds, int cantidad)
    {
        var extras = opcionIds.Sum(id => variante.Grupos.SelectMany(g => g.Opciones).FirstOrDefault(o => o.Id == id)?.PrecioExtra ?? 0m);
        var resultado = ValidadorPedido.Validar(
            ofrecido, [new LineaSolicitada(variante.Id, opcionIds, cantidad, variante.Precio + extras)]);
        return resultado.Lineas.Count == 1 && resultado.Cambios.Count == 0;
    }

    private async Task<bool> YaAplicadoAsync(MensajeEntranteWhatsApp mensaje, CancellationToken ct)
    {
        var carrito = await carritos.ObtenerAsync(mensaje.Telefono, ct);
        return carrito is not null && carrito.EstaVigente(reloj.Ahora) && carrito.UltimoMensajeAplicado == mensaje.IdWhatsApp;
    }

    /// <summary>Empieza los grupos de la variante; sin grupos pregunta la cantidad (026/RF-03).</summary>
    private async Task EmpezarOPreguntarCantidadAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, Guid varianteId, CancellationToken ct)
    {
        if (!await opciones.EmpezarAsync(mensaje, conversacion, varianteId, ct))
        {
            await PreguntarCantidadAsync(mensaje, conversacion, varianteId, TextosBotWhatsApp.PreguntaCantidad, ct);
        }
    }

    /// <summary>«Ver carrito» / CARRITO (024/RF-13, RF-14, RF-16): resumen y botones Agregar más · Editar carrito · Terminar pedido.</summary>
    public Task VerCarritoAsync(MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp menu, CancellationToken ct) =>
        EnviarResumenAsync(mensaje, menu, null, ct);

    /// <summary>
    /// Resumen del carrito vigente con sus tres botones (027/RF-01), precedido del <paramref name="aviso"/> si no es
    /// <c>null</c>; sin líneas que mostrar, «Tu carrito está vacío.» y las categorías.
    /// </summary>
    public async Task EnviarResumenAsync(MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp menu, string? aviso, CancellationToken ct)
    {
        if (aviso is not null)
        {
            await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(aviso), ct);
        }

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
                    new BotonRespuesta(PaginadorListasWhatsApp.IdEditarCarrito, TextosBotWhatsApp.BotonEditarCarrito),
                    new BotonRespuesta(PaginadorListasWhatsApp.IdTerminar, TextosBotWhatsApp.BotonTerminar),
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
    /// líneas ya no existen. Un carrito caducado no se borra en esta lectura: se trata como vacío y queda para la purga periódica (RF-17), que lo elimina en aproximadamente un minuto.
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

    /// <summary>La lista de categorías (primera página), o el aviso de menú vacío.</summary>
    public Task EnviarCategoriasAsync(MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp menu, CancellationToken ct) =>
        EnviarAsync(mensaje, ListaCategoriasWhatsApp.Mensaje(menu, 1), ct);

    private static bool EstaALaVenta(VistaMenuWhatsApp menu, Guid varianteId) =>
        menu.Categorias.SelectMany(c => c.Platillos).Any(p => p.Variantes.Any(v => v.Id == varianteId));

    private async Task PreguntarCantidadAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, Guid varianteId, string cuerpo, CancellationToken ct,
        IReadOnlyList<Guid>? opcionIds = null)
    {
        // Conserva las opciones elegidas: el mensaje empezó borrando la elección.
        conversacion.EmpezarEleccion(varianteId, Guid.Empty);
        foreach (var opcion in opcionIds ?? [])
        {
            conversacion.ElegirOpcion(opcion);
        }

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
