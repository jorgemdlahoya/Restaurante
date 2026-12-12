using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Sucursales.EstadoAtencion;
using Restaurante.Domain.WhatsApp;
using Restaurante.Application.Features.WhatsApp.Mensajes;

namespace Restaurante.Application.Features.WhatsApp.Bot;

/// <summary>
/// Decide la respuesta a un mensaje de un cliente (023/RF-09 a RF-20, 024), en este orden: BAJA (+ vaciar carrito),
/// sucursal inactiva, CANCELAR, reintento de un agregado ya aplicado, fuera de horario, CARRITO/TERMINAR, bienvenida
/// (+ recordatorio del carrito), selección, espera de la cantidad, ayuda. Toda acción salvo la espera borra la espera.
/// Nunca registra teléfonos, textos ni el contenido del carrito.
/// </summary>
public sealed class BotMenuWhatsApp(
    ISucursalRepository sucursales,
    ICierreTemporalRepository cierres,
    IRestauranteRepository restaurantes,
    MenuWhatsApp menu,
    IConversacionWhatsAppRepository conversaciones,
    IBajaAvisosRepository bajas,
    ICarritoWhatsAppRepository carritos,
    BotCarritoWhatsApp carrito,
    IMensajeroWhatsApp mensajero,
    IReloj reloj,
    OpcionesWhatsApp opciones)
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
        if (conversacion is null)
        {
            conversacion = ConversacionWhatsApp.Iniciar(mensaje.RestauranteId, mensaje.SucursalId, mensaje.Telefono, ahora);
            conversaciones.Agregar(conversacion);
        }

        conversacion.DejarDeEsperar();
        var categoriaId = await DecidirAsync(mensaje, intencion, conversacion, vigente, espera, restaurante, sucursal, ahora, ct);
        conversacion.Registrar(ahora, categoriaId);
    }

    /// <summary>Pasos 3 a 10 del orden de decisión (024, diseño); devuelve la categoría en navegación, si la hay.</summary>
    private async Task<Guid?> DecidirAsync(
        MensajeEntranteWhatsApp mensaje,
        IntencionCliente intencion,
        ConversacionWhatsApp conversacion,
        bool vigente,
        Guid? espera,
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

        // 4. Reintento de un agregado ya aplicado (RNF-03): no se suma otra vez.
        var actual = await carritos.ObtenerAsync(mensaje.Telefono, ct);
        if (actual?.UltimoMensajeAplicado is { } aplicado && aplicado == mensaje.IdWhatsApp)
        {
            switch (intencion)
            {
                case IntencionCliente.Seleccion { Valor: SeleccionLista.CantidadElegida elegida }:
                    // El carrito devuelve YaAplicado y se reenvía la confirmación con el carrito actual.
                    await carrito.AgregarAsync(
                        mensaje, conversacion, elegida.VarianteId, elegida.Cantidad, await menu.CargarAsync(ct), ct);
                    return null;
                case IntencionCliente.Cantidad:
                    // La espera ya se borró en el primer intento: no se puede saber la variante; se muestra el carrito.
                    await carrito.VerCarritoAsync(mensaje, await menu.CargarAsync(ct), ct);
                    return null;
            }
        }

        var esSeleccion = intencion is IntencionCliente.Seleccion;
        var esComandoCarrito = intencion is IntencionCliente.VerCarrito or IntencionCliente.Terminar
            or IntencionCliente.Seleccion { Valor: SeleccionLista.VerCarrito or SeleccionLista.Terminar };
        var esBienvenida = !esSeleccion && !esComandoCarrito
            && (!vigente || intencion is IntencionCliente.Menu or IntencionCliente.Saludo);
        var esAyuda = !esSeleccion && !esComandoCarrito && !esBienvenida
            && espera is null && intencion is not IntencionCliente.Cantidad;

        // 5. Fuera de horario (023/RF-11, 024/RF-12): la espera ya quedó borrada y el carrito no cambia. La ayuda pura
        // (texto no reconocido sin espera) se responde como en la 023.
        if (!esAyuda)
        {
            var cerrado = await MensajeDeCierreAsync(sucursal, ahora, ct);
            if (cerrado is not null)
            {
                await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(cerrado), ct);
                return null;
            }
        }

        // 6. CARRITO / TERMINAR (RF-13, RF-15, RF-16): aunque la conversación haya caducado.
        if (esComandoCarrito)
        {
            var vista = await menu.CargarAsync(ct);
            if (intencion is IntencionCliente.Terminar or IntencionCliente.Seleccion { Valor: SeleccionLista.Terminar })
            {
                await carrito.TerminarAsync(mensaje, vista, ct);
            }
            else
            {
                await carrito.VerCarritoAsync(mensaje, vista, ct);
            }

            return null;
        }

        // 7. Bienvenida (023/RF-09, RF-14) + recordatorio del carrito (RF-18).
        if (esBienvenida)
        {
            await EnviarBienvenidaAsync(mensaje, restaurante, sucursal.Nombre, ct);
            return null;
        }

        // 8. Selección de lista o botón.
        if (intencion is IntencionCliente.Seleccion seleccion)
        {
            return await AtenderSeleccionAsync(mensaje, conversacion, seleccion.Valor, ct);
        }

        // 9. Espera de la cantidad (RF-05, RF-06).
        if (espera is { } varianteId)
        {
            if (intencion is IntencionCliente.Cantidad cantidad)
            {
                await carrito.AgregarAsync(mensaje, conversacion, varianteId, cantidad.Valor, await menu.CargarAsync(ct), ct);
            }
            else
            {
                await carrito.RepreguntarCantidadAsync(mensaje, conversacion, varianteId, ct);
            }

            return null;
        }

        // 10. Ayuda (RF-21).
        await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.Ayuda), ct);
        return null;
    }

    /// <summary>Horario estricto (sin margen de cierre): el mensaje de la calculadora más un punto, o <c>null</c> si abierta.</summary>
    private async Task<string?> MensajeDeCierreAsync(Domain.Sucursales.Sucursal sucursal, DateTimeOffset ahora, CancellationToken ct)
    {
        var zona = TimeZoneInfo.FindSystemTimeZoneById(sucursal.ZonaHoraria);
        var horario = await sucursales.ObtenerHorarioAsync(ct);
        var vigentes = await cierres.ListarDesdeAsync(ahora, ct);
        var estado = CalculadoraEstadoAtencion.Calcular(ahora, zona, horario, vigentes);
        return estado.Abierta ? null : $"{estado.Mensaje ?? CalculadoraEstadoAtencion.MensajeSinApertura}.";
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
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, SeleccionLista seleccion, CancellationToken ct)
    {
        var vista = await menu.CargarAsync(ct);
        switch (seleccion)
        {
            case SeleccionLista.Agregar agregar:
                await carrito.ElegirAgregarAsync(mensaje, conversacion, agregar.PlatilloId, vista, ct);
                return null;
            case SeleccionLista.Variante variante:
                await carrito.ElegirVarianteAsync(mensaje, conversacion, variante.VarianteId, vista, ct);
                return null;
            case SeleccionLista.CantidadElegida elegida:
                await carrito.AgregarAsync(mensaje, conversacion, elegida.VarianteId, elegida.Cantidad, vista, ct);
                return null;
            case SeleccionLista.PaginaCategorias pagina:
                await EnviarCategoriasAsync(mensaje, vista, pagina.Pagina, ct);
                return null;
            case SeleccionLista.VolverCategorias:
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
                var botones = new List<BotonRespuesta>();
                if (encontrado.SePuedePedir)
                {
                    botones.Add(new BotonRespuesta(
                        PaginadorListasWhatsApp.IdAgregar(encontrado.Id),
                        TextoWhatsApp.Recortar(TextosBotWhatsApp.BotonAgregar, TextoWhatsApp.LimiteTituloBoton)));
                }

                botones.Add(new BotonRespuesta(
                    $"plas:{encontrado.CategoriaId:N}:1",
                    TextoWhatsApp.Recortar(TextosBotWhatsApp.BotonPlatillos, TextoWhatsApp.LimiteTituloBoton)));
                botones.Add(new BotonRespuesta(
                    "volver:cats",
                    TextoWhatsApp.Recortar(TextosBotWhatsApp.BotonCategorias, TextoWhatsApp.LimiteTituloBoton)));
                await EnviarAsync(
                    mensaje,
                    new MensajeSalienteWhatsApp.Botones(
                        encontrado.SePuedePedir ? TextosBotWhatsApp.CuerpoBotonesDetalle : TextosBotWhatsApp.NoSePuedePedir,
                        botones),
                    ct);
                return encontrado.CategoriaId;
            default:
                // VerCarrito y Terminar se atienden antes (paso 6); cualquier otra opción futura no queda sin respuesta.
                await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.Ayuda), ct);
                return null;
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
