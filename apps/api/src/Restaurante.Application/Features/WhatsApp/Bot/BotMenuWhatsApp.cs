using Restaurante.Application.Abstracciones;
using Restaurante.Domain.WhatsApp;
using Restaurante.Application.Features.WhatsApp.Mensajes;

namespace Restaurante.Application.Features.WhatsApp.Bot;

/// <summary>
/// Decide la respuesta a un mensaje de un cliente (023/RF-09 a RF-20, 024 a 027), en este orden: BAJA (+ vaciar
/// carrito), sucursal inactiva, CANCELAR, reintento de un agregado o una edición ya aplicados, fuera de horario (las
/// acciones de cierre con el margen de 30 min), CARRITO/TERMINAR, saludo esperando el nombre, bienvenida (+ recordatorio
/// del carrito), selección (también los toques de opción, Listo y páginas de la 026, que sin elección en un grupo
/// responden «Esa elección ya terminó…», y la edición del carrito de la 027), texto con la elección en un grupo (reenvía
/// el grupo), espera de la cantidad, espera de la cantidad de una línea (027), nombre esperado, ayuda. La elección de
/// opciones y la línea en espera se capturan al inicio (sólo si la conversación está vigente) y se borran: sólo los
/// pasos que las continúan las vuelven a fijar. Toda acción salvo la espera borra la espera de la cantidad;
/// toda acción salvo el saludo, el nombre y las de cierre deja de esperar el nombre. Nunca registra teléfonos, nombres,
/// textos ni el contenido del carrito.
/// </summary>
public sealed class BotMenuWhatsApp(
    ISucursalRepository sucursales,
    IRestauranteRepository restaurantes,
    MenuWhatsApp menu,
    IConversacionWhatsAppRepository conversaciones,
    IBajaAvisosRepository bajas,
    ICarritoWhatsAppRepository carritos,
    BotCarritoWhatsApp carrito,
    BotCierreWhatsApp cierre,
    AtencionWhatsApp atencion,
    IMensajeroWhatsApp mensajero,
    IReloj reloj,
    OpcionesWhatsApp opciones,
    BotOpcionesWhatsApp opcionesBot,
    BotEdicionCarritoWhatsApp edicion)
{
    /// <summary>Responde al mensaje y actualiza la conversación; no guarda (lo hace quien llama).</summary>
    public async Task AtenderAsync(MensajeEntranteWhatsApp mensaje, CancellationToken ct)
    {
        var ahora = reloj.Ahora;
        var intencion = InterpreteMensajeCliente.Interpretar(mensaje.Tipo, mensaje.Texto, mensaje.IdRespuesta);
        var conversacion = await conversaciones.ObtenerAsync(mensaje.Telefono, ct);

        // 1. BAJA (023/RF-20, 024/RF-20): también vacía el carrito.
        if (intencion is IntencionCliente.Baja)
        {
            await bajas.DarDeBajaAsync(mensaje.RestauranteId, mensaje.SucursalId, mensaje.Telefono, ahora, ct);
            await carrito.VaciarPorBajaAsync(mensaje, ct);
            conversacion?.Terminar();
            await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.Baja), ct);
            return;
        }

        // 2. Sucursal o restaurante inactivos.
        var sucursal = await sucursales.ObtenerPorIdAsync(mensaje.SucursalId, ct);
        // Un restaurante desactivado por la plataforma se trata igual que una sucursal inactiva (RF-12).
        var restaurante = await restaurantes.ObtenerPorIdAsync(mensaje.RestauranteId, ct);
        if (sucursal is null || !sucursal.Activa || restaurante is null || !restaurante.Activo)
        {
            await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.Inactiva), ct);
            return;
        }

        var vigente = conversacion?.EstaVigente(ahora) ?? false;
        // Sólo una conversación vigente espera la cantidad (024/RF-05); toda acción salvo esa espera la borra: se borra
        // aquí y el paso de la espera (o preguntar la cantidad) la vuelve a fijar.
        var espera = vigente ? conversacion!.VarianteEnEspera : null;
        var eleccion = vigente ? EleccionWhatsApp.Desde(conversacion!) : null;
        // La cantidad de una línea en espera (027/RF-07, RF-11) sigue la misma regla.
        var lineaEnEspera = vigente ? conversacion!.LineaEnEspera : null;
        if (conversacion is null)
        {
            conversacion = ConversacionWhatsApp.Iniciar(mensaje.RestauranteId, mensaje.SucursalId, mensaje.Telefono, ahora);
            conversaciones.Agregar(conversacion);
        }

        conversacion.DejarDeEsperar();
        var categoriaId = await DecidirAsync(
            mensaje, intencion, conversacion, vigente, espera, eleccion, lineaEnEspera, restaurante, sucursal, ahora, ct);
        conversacion.Registrar(ahora, categoriaId);
    }

    /// <summary>Pasos 3 a 12 del orden de decisión (025, diseño); devuelve la categoría en navegación, si la hay.</summary>
    private async Task<Guid?> DecidirAsync(
        MensajeEntranteWhatsApp mensaje,
        IntencionCliente intencion,
        ConversacionWhatsApp conversacion,
        bool vigente,
        Guid? espera,
        EleccionWhatsApp? eleccion,
        Guid? lineaEnEspera,
        Domain.Restaurantes.Restaurante restaurante,
        Domain.Sucursales.Sucursal sucursal,
        DateTimeOffset ahora,
        CancellationToken ct)
    {
        // 3. CANCELAR (RF-19): también fuera de horario.
        if (intencion is IntencionCliente.Cancelar)
        {
            await carrito.CancelarAsync(mensaje, conversacion, await menu.CargarAsync(ct), ct);
            return null;
        }

        // 4. Reintento de un agregado o una edición ya aplicados (024/RNF-03, 027/RF-17): no se aplica otra vez.
        var actual = await carritos.ObtenerAsync(mensaje.Telefono, ct);
        if (actual?.UltimoMensajeAplicado is { } aplicado && aplicado == mensaje.IdWhatsApp)
        {
            switch (intencion)
            {
                case IntencionCliente.Seleccion { Valor: SeleccionLista.CantidadElegida elegida }:
                    // El carrito devuelve YaAplicado y se reenvía la confirmación con el carrito actual.
                    actual.DejarDeEsperarNombre();
                    await carrito.AgregarCantidadAsync(
                        mensaje, conversacion, elegida.VarianteId, elegida.Cantidad, await menu.CargarAsync(ct), eleccion, ct);
                    return null;
                case IntencionCliente.Cantidad:
                case IntencionCliente.Seleccion { Valor: SeleccionLista.QuitarLinea or SeleccionLista.ConfirmarQuitarLinea }:
                    // La espera ya se borró en el primer intento: no se puede saber la variante (ni la línea); se
                    // muestra el carrito. Un «Quitar»/«Sí, quitar» repetido tampoco se aplica otra vez (027/RF-17).
                    actual.DejarDeEsperarNombre();
                    await carrito.VerCarritoAsync(mensaje, await menu.CargarAsync(ct), ct);
                    return null;
            }
        }

        var esSeleccion = intencion is IntencionCliente.Seleccion;
        var esTerminar = intencion is IntencionCliente.Terminar or IntencionCliente.Seleccion { Valor: SeleccionLista.Terminar };
        var esComandoCarrito = esTerminar
            || intencion is IntencionCliente.VerCarrito or IntencionCliente.Seleccion { Valor: SeleccionLista.VerCarrito };
        var esBienvenida = !esSeleccion && !esComandoCarrito
            && (!vigente || intencion is IntencionCliente.Menu or IntencionCliente.Saludo);
        // Sólo una conversación vigente con el carrito vigente espera el nombre (025/RF-03, RF-04); sólo un texto (no un
        // botón con id malformado) que no es comando ni saludo se toma como nombre.
        var esperandoNombre = vigente && actual is { PasoCierre: PasoCierreWhatsApp.EsperandoNombre }
            && actual.EstaVigente(ahora);
        // Con una variante o una línea esperando su cantidad (027/RF-10) el texto es para esa espera, no un nombre.
        var esNombre = esperandoNombre && espera is null && lineaEnEspera is null
            && mensaje.Tipo == TipoMensajeEntrante.Texto
            && intencion is IntencionCliente.NoReconocido or IntencionCliente.Cantidad;
        var esSaludoEsperandoNombre = esperandoNombre && intencion is IntencionCliente.Saludo;
        var esAccionDeCierre = esTerminar || esNombre
            || intencion is IntencionCliente.Seleccion { Valor: SeleccionLista.UsarNombre or SeleccionLista.Confirmar };

        // 5. Fuera de horario (023/RF-11, 024/RF-12, 025/RF-14): las acciones de cierre siguen dentro del margen de 30 min
        // tras el cierre; todo lo demás (incluido un texto no reconocido) recibe el cerrado. La espera de la cantidad ya
        // quedó borrada y el carrito (con su paso del cierre) no cambia.
        {
            var cerrado = await atencion.MensajeCerradoAsync(sucursal, ahora, ct);
            if (cerrado is not null && !(esAccionDeCierre && await atencion.AceptaPedidosAsync(sucursal, ahora, ct)))
            {
                await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(cerrado), ct);
                return null;
            }
        }

        // Toda acción salvo el saludo esperando el nombre (paso 7), el nombre (paso 11) y las de cierre deja de esperar el
        // nombre (025/RF-04).
        if (!esAccionDeCierre && !esSaludoEsperandoNombre)
        {
            actual?.DejarDeEsperarNombre();
        }

        // 6. CARRITO (024/RF-13, RF-16) / TERMINAR (025/RF-01): aunque la conversación haya caducado.
        if (esComandoCarrito)
        {
            var vista = await menu.CargarAsync(ct);
            if (esTerminar)
            {
                await cierre.IniciarAsync(mensaje, restaurante, sucursal, vista, ct);
            }
            else
            {
                await carrito.VerCarritoAsync(mensaje, vista, ct);
            }

            return null;
        }

        // 7. Saludo esperando el nombre (025/RF-04): repite la petición.
        if (esSaludoEsperandoNombre)
        {
            await cierre.RepetirPeticionAsync(mensaje, actual!, ct);
            return null;
        }

        // 8. Bienvenida (023/RF-09, RF-14) + recordatorio del carrito (RF-18).
        if (esBienvenida)
        {
            await EnviarBienvenidaAsync(mensaje, restaurante, sucursal.Nombre, ct);
            return null;
        }

        // 9. Selección de lista o botón.
        if (intencion is IntencionCliente.Seleccion seleccion)
        {
            return await AtenderSeleccionAsync(mensaje, conversacion, seleccion.Valor, actual, eleccion, restaurante, sucursal, ct);
        }

        // 10. Elección de opciones en un grupo (026/RF-10): un texto (también un número) reenvía el grupo en curso y
        // conserva lo elegido. Con la elección esperando la cantidad sigue la espera de la 024.
        if (eleccion is { EsperandoCantidad: false })
        {
            var resultado = await opcionesBot.ReenviarAsync(mensaje, conversacion, eleccion, ct);
            await ResponderResultadoAsync(mensaje, conversacion, resultado, await menu.CargarAsync(ct), ct);
            return null;
        }

        // Espera de la cantidad (024/RF-05, RF-06).
        if (espera is { } varianteId)
        {
            if (intencion is IntencionCliente.Cantidad cantidad)
            {
                await carrito.AgregarCantidadAsync(
                    mensaje, conversacion, varianteId, cantidad.Valor, await menu.CargarAsync(ct), eleccion, ct);
            }
            else
            {
                await carrito.RepreguntarCantidadAsync(mensaje, conversacion, varianteId, ct, eleccion);
            }

            return null;
        }

        // Cantidad de una línea (027/RF-08 a RF-10): 1–99 la cambia, 0 pide confirmar y cualquier otra cosa repite la
        // pregunta y sigue esperando.
        if (lineaEnEspera is { } lineaId)
        {
            await edicion.RecibirCantidadAsync(mensaje, conversacion, await menu.CargarAsync(ct), lineaId, intencion, ct);
            return null;
        }

        // 11. Nombre esperado (025/RF-03).
        if (esNombre)
        {
            await cierre.RecibirNombreAsync(
                mensaje, restaurante, sucursal, await menu.CargarAsync(ct), mensaje.Texto ?? string.Empty, ct);
            return null;
        }

        // 12. Ayuda (024/RF-21).
        await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.Ayuda), ct);
        return null;
    }

    private async Task EnviarBienvenidaAsync(
        MensajeEntranteWhatsApp mensaje, Domain.Restaurantes.Restaurante restaurante, string nombreSucursal, CancellationToken ct)
    {
        var url = $"{opciones.UrlWebPublica.TrimEnd('/')}/r/{restaurante.Slug}/aviso-de-privacidad";
        var vista = await menu.CargarAsync(ct);

        if (vista.Categorias.Count == 0)
        {
            await EnviarAsync(
                mensaje,
                new MensajeSalienteWhatsApp.Texto(
                    TextosBotWhatsApp.BienvenidaSinMenu(restaurante.Nombre, nombreSucursal, url)),
                ct);
            return;
        }

        await EnviarAsync(
            mensaje,
            ListaCategorias(vista, 1, TextosBotWhatsApp.Bienvenida(restaurante.Nombre, nombreSucursal, url)),
            ct);
        await carrito.EnviarRecordatorioAsync(mensaje, vista, ct);
    }

    /// <summary>Atiende la opción elegida; devuelve la categoría en navegación (para la conversación) si la hay.</summary>
    private async Task<Guid?> AtenderSeleccionAsync(
        MensajeEntranteWhatsApp mensaje,
        ConversacionWhatsApp conversacion,
        SeleccionLista seleccion,
        CarritoWhatsApp? actual,
        EleccionWhatsApp? eleccion,
        Domain.Restaurantes.Restaurante restaurante,
        Domain.Sucursales.Sucursal sucursal,
        CancellationToken ct)
    {
        var vista = await menu.CargarAsync(ct);
        switch (seleccion)
        {
            case SeleccionLista.UsarNombre:
                await cierre.UsarNombreAsync(mensaje, restaurante, sucursal, vista, ct);
                return null;
            case SeleccionLista.Confirmar confirmar:
                await cierre.ConfirmarAsync(mensaje, restaurante, sucursal, vista, confirmar.CarritoId, confirmar.Version, ct);
                return null;
            case SeleccionLista.Agregar agregar:
                await carrito.ElegirAgregarAsync(mensaje, conversacion, agregar.PlatilloId, vista, ct);
                return null;
            case SeleccionLista.Variante variante:
                await carrito.ElegirVarianteAsync(mensaje, conversacion, variante.VarianteId, vista, ct);
                return null;
            case SeleccionLista.CantidadElegida elegida:
                await carrito.AgregarCantidadAsync(mensaje, conversacion, elegida.VarianteId, elegida.Cantidad, vista, eleccion, ct);
                return null;
            case SeleccionLista.Opcion or SeleccionLista.Listo or SeleccionLista.VolverAElegir or SeleccionLista.PaginaOpciones:
                // Sin elección capturada (descartada o caducada) la elección ya terminó (026/RF-11, RF-12). Con la
                // elección esperando la cantidad (doble toque) BotOpciones vuelve a pedirla y conserva las opciones.
                if (eleccion is null)
                {
                    await carrito.EnviarEleccionTerminadaAsync(mensaje, vista, ct);
                    return null;
                }

                var paso = seleccion switch
                {
                    SeleccionLista.Opcion opcion => opcionesBot.ElegirOpcionAsync(mensaje, conversacion, eleccion, opcion.OpcionId, ct),
                    SeleccionLista.Listo listo => opcionesBot.ListoAsync(mensaje, conversacion, eleccion, listo.GrupoId, ct),
                    SeleccionLista.VolverAElegir rehacer => opcionesBot.VolverAElegirAsync(mensaje, conversacion, eleccion, rehacer.GrupoId, ct),
                    SeleccionLista.PaginaOpciones pagina => opcionesBot.PaginaAsync(mensaje, conversacion, eleccion, pagina.GrupoId, pagina.Pagina, ct),
                    _ => throw new InvalidOperationException(),
                };
                await ResponderResultadoAsync(mensaje, conversacion, await paso, vista, ct);
                return null;
            case SeleccionLista.EditarCarrito:
                await edicion.MostrarLineasAsync(mensaje, vista, 1, ct);
                return null;
            case SeleccionLista.PaginaLineas paginaLineas:
                await edicion.MostrarLineasAsync(mensaje, vista, paginaLineas.Pagina, ct);
                return null;
            case SeleccionLista.Linea linea:
                await edicion.MostrarLineaAsync(mensaje, vista, linea.LineaId, ct);
                return null;
            case SeleccionLista.QuitarLinea quitar:
                await edicion.QuitarAsync(mensaje, vista, quitar.LineaId, ct);
                return null;
            case SeleccionLista.CambiarCantidadLinea cambiar:
                await edicion.PedirCantidadAsync(mensaje, conversacion, vista, cambiar.LineaId, ct);
                return null;
            case SeleccionLista.ConfirmarQuitarLinea confirmarQuitar:
                await edicion.ConfirmarQuitarAsync(mensaje, vista, confirmarQuitar.LineaId, ct);
                return null;
            case SeleccionLista.PaginaCategorias pagina:
                await EnviarCategoriasAsync(mensaje, vista, pagina.Pagina, ct);
                return null;
            case SeleccionLista.VolverCategorias:
                // «Agregar más» del resumen final deja el cierre sin efecto (025/RF-12).
                if (actual is { PasoCierre: PasoCierreWhatsApp.ResumenMostrado })
                {
                    actual.ReiniciarCierre();
                }

                await EnviarCategoriasAsync(mensaje, vista, 1, ct);
                return null;
            case SeleccionLista.Categoria categoria:
                return await EnviarPlatillosAsync(mensaje, vista, categoria.Id, 1, ct);
            case SeleccionLista.PaginaPlatillos pagina:
                return await EnviarPlatillosAsync(mensaje, vista, pagina.CategoriaId, pagina.Pagina, ct);
            case SeleccionLista.Platillo platillo:
                var encontrado = vista.Categorias.SelectMany(c => c.Platillos).FirstOrDefault(p => p.Id == platillo.Id);
                if (encontrado is null)
                {
                    await EnviarNoDisponibleAsync(mensaje, vista, ct);
                    return null;
                }

                await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(DetallePlatilloWhatsApp.Texto(encontrado)), ct);
                var botones = new List<BotonRespuesta>
                {
                    new(
                        PaginadorListasWhatsApp.IdAgregar(encontrado.Id),
                        TextoWhatsApp.Recortar(TextosBotWhatsApp.BotonAgregar, TextoWhatsApp.LimiteTituloBoton)),
                };

                botones.Add(new BotonRespuesta(
                    $"plas:{encontrado.CategoriaId:N}:1",
                    TextoWhatsApp.Recortar(TextosBotWhatsApp.BotonPlatillos, TextoWhatsApp.LimiteTituloBoton)));
                botones.Add(new BotonRespuesta(
                    "volver:cats",
                    TextoWhatsApp.Recortar(TextosBotWhatsApp.BotonCategorias, TextoWhatsApp.LimiteTituloBoton)));
                await EnviarAsync(
                    mensaje,
                    new MensajeSalienteWhatsApp.Botones(TextosBotWhatsApp.CuerpoBotonesDetalle, botones),
                    ct);
                return encontrado.CategoriaId;
            default:
                // VerCarrito y Terminar se atienden antes (paso 6); cualquier otra opción futura no queda sin respuesta.
                await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.Ayuda), ct);
                return null;
        }
    }

    /// <summary>Lo que sigue a un paso del recorrido de grupos: nada si se envió la lista, la cantidad o «no disponible».</summary>
    private async Task ResponderResultadoAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, ResultadoOpciones resultado, VistaMenuWhatsApp vista,
        CancellationToken ct)
    {
        switch (resultado)
        {
            case ResultadoOpciones.PedirCantidad pedir:
                await carrito.PedirCantidadAsync(mensaje, conversacion, pedir.VarianteId, ct);
                break;
            case ResultadoOpciones.NoDisponible:
                await EnviarNoDisponibleAsync(mensaje, vista, ct);
                break;
        }
    }

    private async Task<Guid?> EnviarPlatillosAsync(
        MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp vista, Guid categoriaId, int pagina, CancellationToken ct)
    {
        var categoria = vista.Categorias.FirstOrDefault(c => c.Id == categoriaId);
        if (categoria is null)
        {
            await EnviarNoDisponibleAsync(mensaje, vista, ct);
            return null;
        }

        var items = categoria.Platillos
            .Select(p => (
                p.Id,
                Titulo: TextoWhatsApp.TituloFila(p.Nombre, p.NombreCorto),
                Descripcion: (string?)TextoWhatsApp.DescripcionPlatillo(
                    p.Variantes.Min(v => v.Precio), p.Variantes.Count > 1, p.Descripcion)))
            .ToList();
        var filas = PaginadorListasWhatsApp.Platillos(categoria.Id, items, pagina);
        await EnviarAsync(
            mensaje,
            new MensajeSalienteWhatsApp.Lista(
                TextosBotWhatsApp.CuerpoPlatillos(categoria.Nombre),
                TextoWhatsApp.Recortar(TextosBotWhatsApp.BotonPlatillos, TextoWhatsApp.LimiteBotonLista),
                filas),
            ct);
        return categoria.Id;
    }

    private async Task EnviarNoDisponibleAsync(MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp vista, CancellationToken ct)
    {
        await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.NoDisponible), ct);
        await EnviarCategoriasAsync(mensaje, vista, 1, ct);
    }

    private Task EnviarCategoriasAsync(MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp vista, int pagina, CancellationToken ct) =>
        EnviarAsync(
            mensaje,
            vista.Categorias.Count == 0
                ? new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.SinPlatillos)
                : ListaCategorias(vista, pagina, TextosBotWhatsApp.CuerpoCategorias),
            ct);

    private static MensajeSalienteWhatsApp.Lista ListaCategorias(VistaMenuWhatsApp vista, int pagina, string cuerpo) =>
        ListaCategoriasWhatsApp.Armar(vista, pagina, cuerpo);

    private Task EnviarAsync(MensajeEntranteWhatsApp mensaje, MensajeSalienteWhatsApp respuesta, CancellationToken ct) =>
        mensajero.EnviarAsync(mensaje.RestauranteId, mensaje.SucursalId, mensaje.Telefono, respuesta, ct);
}
