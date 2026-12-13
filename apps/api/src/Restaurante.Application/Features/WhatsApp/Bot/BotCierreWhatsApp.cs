using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.WhatsApp;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;
using SucursalEntidad = Restaurante.Domain.Sucursales.Sucursal;

namespace Restaurante.Application.Features.WhatsApp.Bot;

/// <summary>
/// Conversación del cierre del pedido (025/RF-01, RF-02, RF-03, RF-05, RF-15): pide el nombre (con «Usar {nombre}»),
/// lo valida y muestra el resumen final con Confirmar pedido · Agregar más. Los métodos no guardan (lo hace quien
/// llama) y nunca registran teléfonos, nombres, textos ni contenido del pedido.
/// </summary>
public sealed class BotCierreWhatsApp(
    ICarritoWhatsAppRepository carritos,
    ResumenFinalWhatsApp resumenFinal,
    ResumenCarritoWhatsApp resumen,
    IPedidoRepository pedidos,
    IProveedorAvisoPrivacidad avisos,
    BotCarritoWhatsApp botCarrito,
    IMensajeroWhatsApp mensajero,
    IReloj reloj,
    OpcionesWhatsApp opciones)
{
    /// <summary>«Terminar pedido» / TERMINAR: pide el nombre o responde sin aviso / carrito vacío.</summary>
    public async Task IniciarAsync(
        MensajeEntranteWhatsApp mensaje, RestauranteEntidad restaurante, SucursalEntidad sucursal, VistaMenuWhatsApp menu,
        CancellationToken ct)
    {
        if (await avisos.ObtenerAsync(restaurante.Slug.ToLowerInvariant(), ct) is null)
        {
            await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.SinAviso), ct);
            return;
        }

        var carrito = await carritos.ObtenerAsync(mensaje.Telefono, ct);
        if (carrito is null || !carrito.EstaVigente(reloj.Ahora))
        {
            await EnviarVacioAsync(mensaje, menu, ct);
            return;
        }

        var calculado = await resumenFinal.CalcularAsync(carrito, ct);
        if (calculado.Vista.Lineas.Count == 0)
        {
            await EnviarVacioAsync(mensaje, menu, ct);
            return;
        }

        var quitados = await QuitarNoDisponiblesAsync(carrito, calculado, ct);
        carrito.EsperarNombre();
        var cuerpo = quitados.Count > 0 ? TextosBotWhatsApp.Quitamos(quitados) : TextosBotWhatsApp.PeticionNombre;
        await EnviarPeticionAsync(mensaje, carrito, cuerpo, ct);
    }

    /// <summary>El texto que el cliente escribió mientras se esperaba su nombre.</summary>
    public async Task RecibirNombreAsync(
        MensajeEntranteWhatsApp mensaje, RestauranteEntidad restaurante, SucursalEntidad sucursal, VistaMenuWhatsApp menu,
        string texto, CancellationToken ct)
    {
        var carrito = await carritos.ObtenerAsync(mensaje.Telefono, ct);
        if (carrito is null || !carrito.EstaVigente(reloj.Ahora))
        {
            await EnviarVacioAsync(mensaje, menu, ct);
            return;
        }

        if (NombreCliente.Errores(texto).Count > 0)
        {
            await EnviarPeticionAsync(mensaje, carrito, TextosBotWhatsApp.NombreInvalido, ct);
            return;
        }

        await MostrarResumenAsync(mensaje, carrito, restaurante, sucursal, menu, NombreCliente.Normalizar(texto), ct);
    }

    /// <summary>Botón «Usar {nombre}»: resumen con el nombre recordado; sin él se comporta como <see cref="IniciarAsync"/>.</summary>
    public async Task UsarNombreAsync(
        MensajeEntranteWhatsApp mensaje, RestauranteEntidad restaurante, SucursalEntidad sucursal, VistaMenuWhatsApp menu,
        CancellationToken ct)
    {
        var carrito = await carritos.ObtenerAsync(mensaje.Telefono, ct);
        if (carrito is { PasoCierre: PasoCierreWhatsApp.EsperandoNombre } && carrito.EstaVigente(reloj.Ahora)
            && await NombreRecordadoAsync(mensaje, carrito, ct) is { } nombre)
        {
            await MostrarResumenAsync(mensaje, carrito, restaurante, sucursal, menu, nombre, ct);
            return;
        }

        await IniciarAsync(mensaje, restaurante, sucursal, menu, ct);
    }

    private async Task MostrarResumenAsync(
        MensajeEntranteWhatsApp mensaje, CarritoWhatsApp carrito, RestauranteEntidad restaurante, SucursalEntidad sucursal,
        VistaMenuWhatsApp menu, string nombre, CancellationToken ct)
    {
        var calculado = await resumenFinal.CalcularAsync(carrito, ct);
        var quitados = await QuitarNoDisponiblesAsync(carrito, calculado, ct);
        if (calculado.Vista.Lineas.Count == 0)
        {
            carrito.ReiniciarCierre();
            await EnviarVacioAsync(mensaje, menu, ct);
            return;
        }

        if (quitados.Count > 0)
        {
            await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.QuitamosSolo(quitados)), ct);
        }

        carrito.MostrarResumen(nombre, calculado.Precios);
        var url = $"{opciones.UrlWebPublica.TrimEnd('/')}/r/{restaurante.Slug}/aviso-de-privacidad";
        await EnviarAsync(
            mensaje,
            new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.ResumenFinal(sucursal.Nombre, calculado.Vista, nombre, url)),
            ct);
        await EnviarAsync(
            mensaje,
            new MensajeSalienteWhatsApp.Botones(
                TextosBotWhatsApp.CuerpoBotonesDetalle,
                [
                    new BotonRespuesta(
                        PaginadorListasWhatsApp.IdConfirmar(carrito.Id, carrito.VersionResumen), TextosBotWhatsApp.BotonConfirmar),
                    new BotonRespuesta("volver:cats", TextosBotWhatsApp.BotonAgregarMas),
                ]),
            ct);
    }

    /// <summary>Quita las líneas no disponibles y devuelve los nombres de las que tenían nombre (catálogo borrado no se lista).</summary>
    private async Task<IReadOnlyList<string>> QuitarNoDisponiblesAsync(CarritoWhatsApp carrito, CierreCalculado calculado, CancellationToken ct)
    {
        var nombres = new List<string>();
        foreach (var varianteId in calculado.NoDisponibles)
        {
            if (await resumen.NombreLineaAsync(varianteId, ct) is { } nombre)
            {
                nombres.Add(nombre);
            }

            carrito.Quitar(varianteId);
        }

        return nombres;
    }

    private async Task<string?> NombreRecordadoAsync(MensajeEntranteWhatsApp mensaje, CarritoWhatsApp carrito, CancellationToken ct) =>
        carrito.NombreCliente ?? await pedidos.ObtenerUltimoNombreAsync(mensaje.RestauranteId, mensaje.Telefono, ct);

    /// <summary>Petición (o error) de nombre: botones con «Usar {nombre}» si hay nombre recordado; si no, un texto.</summary>
    private async Task EnviarPeticionAsync(MensajeEntranteWhatsApp mensaje, CarritoWhatsApp carrito, string cuerpo, CancellationToken ct)
    {
        if (await NombreRecordadoAsync(mensaje, carrito, ct) is { } recordado)
        {
            await EnviarAsync(
                mensaje,
                new MensajeSalienteWhatsApp.Botones(
                    cuerpo, [new BotonRespuesta(PaginadorListasWhatsApp.IdUsarNombre, TextosBotWhatsApp.BotonUsarNombre(recordado))]),
                ct);
            return;
        }

        await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(cuerpo), ct);
    }

    private async Task EnviarVacioAsync(MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp menu, CancellationToken ct)
    {
        await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.CarritoVacio), ct);
        await botCarrito.EnviarCategoriasAsync(mensaje, menu, ct);
    }

    private Task EnviarAsync(MensajeEntranteWhatsApp mensaje, MensajeSalienteWhatsApp saliente, CancellationToken ct) =>
        mensajero.EnviarAsync(mensaje.RestauranteId, mensaje.SucursalId, mensaje.Telefono, saliente, ct);
}
