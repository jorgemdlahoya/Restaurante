using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Sucursales.EstadoAtencion;
using Restaurante.Domain.WhatsApp;
using Restaurante.Application.Features.WhatsApp.Mensajes;

namespace Restaurante.Application.Features.WhatsApp.Bot;

/// <summary>
/// Decide la respuesta a un mensaje de un cliente (023/RF-09 a RF-20), en este orden: baja, sucursal inactiva,
/// bienvenida u horario (conversación no vigente, saludo o menú), selección, ayuda. Nunca registra teléfonos ni textos.
/// </summary>
public sealed class BotMenuWhatsApp(
    ISucursalRepository sucursales,
    ICierreTemporalRepository cierres,
    IRestauranteRepository restaurantes,
    MenuWhatsApp menu,
    IConversacionWhatsAppRepository conversaciones,
    IBajaAvisosRepository bajas,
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

        if (intencion is IntencionCliente.Baja)
        {
            await bajas.DarDeBajaAsync(mensaje.RestauranteId, mensaje.SucursalId, mensaje.Telefono, ahora, ct);
            conversacion?.Terminar();
            await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.Baja), ct);
            return;
        }

        var sucursal = await sucursales.ObtenerPorIdAsync(mensaje.SucursalId, ct);
        // Un restaurante desactivado por la plataforma se trata igual que una sucursal inactiva (RF-12).
        var restaurante = await restaurantes.ObtenerPorIdAsync(mensaje.RestauranteId, ct);
        if (sucursal is null || !sucursal.Activa || restaurante is null || !restaurante.Activo)
        {
            await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.Inactiva), ct);
            return;
        }

        var vigente = conversacion?.EstaVigente(ahora) ?? false;
        var esSeleccion = intencion is IntencionCliente.Seleccion;
        var esBienvenida = !esSeleccion && (!vigente || intencion is IntencionCliente.Menu or IntencionCliente.Saludo);

        Guid? categoriaId = null;
        if (!esSeleccion && !esBienvenida)
        {
            await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.Ayuda), ct);
        }
        else
        {
            var cerrado = await MensajeDeCierreAsync(sucursal, ahora, ct);
            if (cerrado is not null)
            {
                await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(cerrado), ct);
            }
            else if (intencion is IntencionCliente.Seleccion seleccion)
            {
                categoriaId = await AtenderSeleccionAsync(mensaje, seleccion.Valor, ct);
            }
            else
            {
                await EnviarBienvenidaAsync(mensaje, restaurante, sucursal.Nombre, ct);
            }
        }

        if (conversacion is null)
        {
            conversacion = ConversacionWhatsApp.Iniciar(mensaje.RestauranteId, mensaje.SucursalId, mensaje.Telefono, ahora);
            conversaciones.Agregar(conversacion);
        }

        conversacion.Registrar(ahora, categoriaId);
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
    }

    /// <summary>Atiende la opción elegida; devuelve la categoría en navegación (para la conversación) si la hay.</summary>
    private async Task<Guid?> AtenderSeleccionAsync(MensajeEntranteWhatsApp mensaje, SeleccionLista seleccion, CancellationToken ct)
    {
        var vista = await menu.CargarAsync(ct);
        switch (seleccion)
        {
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

    private static MensajeSalienteWhatsApp.Lista ListaCategorias(VistaMenuWhatsApp vista, int pagina, string cuerpo)
    {
        var items = vista.Categorias
            .Select(c => (c.Id, Titulo: TextoWhatsApp.TituloFila(c.Nombre, c.NombreCorto), Descripcion: (string?)null))
            .ToList();
        return new MensajeSalienteWhatsApp.Lista(
            cuerpo,
            TextoWhatsApp.Recortar(TextosBotWhatsApp.BotonCategorias, TextoWhatsApp.LimiteBotonLista),
            PaginadorListasWhatsApp.Categorias(items, pagina));
    }

    private Task EnviarAsync(MensajeEntranteWhatsApp mensaje, MensajeSalienteWhatsApp respuesta, CancellationToken ct) =>
        mensajero.EnviarAsync(mensaje.RestauranteId, mensaje.SucursalId, mensaje.Telefono, respuesta, ct);
}
