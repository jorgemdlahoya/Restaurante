using MediatR;
using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Impresion;
using Restaurante.Application.Features.Pedidos;
using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
using Restaurante.Application.Features.Sucursales.EstadoAtencion;
using Restaurante.Application.Features.WhatsApp.Bot;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Features.WhatsApp.Cierre;

/// <summary>
/// «Confirmar pedido» del resumen final (025/RF-07): registra el carrito <paramref name="CarritoId"/> del teléfono, con
/// el resumen en la versión <paramref name="Version"/>, como pedido confirmado de la sucursal del contexto.
/// </summary>
public sealed record CerrarPedidoWhatsAppCommand(string Telefono, Guid CarritoId, int Version, string SlugRestaurante)
    : IRequest<ResultadoCierreWhatsApp>;

/// <summary>Respuesta del cierre; el bot elige el mensaje para cada caso.</summary>
public abstract record ResultadoCierreWhatsApp
{
    private ResultadoCierreWhatsApp() { }

    /// <summary>Se registró el pedido (RF-07).</summary>
    public sealed record Registrado(Pedido Pedido) : ResultadoCierreWhatsApp;

    /// <summary>El carrito ya se había registrado con esa clave: se reenvía su ticket (RF-10).</summary>
    public sealed record YaRegistrado(Pedido Pedido) : ResultadoCierreWhatsApp;

    /// <summary>El resumen ya no corresponde al carrito actual (RF-11).</summary>
    public sealed record NoVigente : ResultadoCierreWhatsApp;

    /// <summary>La sucursal cerró hace más del margen (RF-14); <paramref name="Mensaje"/> es el texto de la 023.</summary>
    public sealed record Cerrado(string Mensaje) : ResultadoCierreWhatsApp;

    /// <summary>El restaurante no tiene aviso de privacidad válido (RF-15).</summary>
    public sealed record SinAviso : ResultadoCierreWhatsApp;

    /// <summary>El teléfono ya hizo el máximo de pedidos por WhatsApp en la última hora (RF-16).</summary>
    public sealed record Limite : ResultadoCierreWhatsApp;

    /// <summary>
    /// El menú cambió desde el resumen (RF-13): <paramref name="Lista"/> sigue el orden del carrito y las líneas quitadas
    /// ya salieron de <paramref name="Carrito"/> (sin guardar). Quien responde usa este carrito y no lo relee.
    /// </summary>
    public sealed record Cambios(IReadOnlyList<CambioCierre> Lista, CarritoWhatsApp Carrito) : ResultadoCierreWhatsApp;
}

/// <summary>
/// Cambio de una línea del carrito: quitada (no disponible, o con una opción que ya no se ofrece) o con otro precio
/// unitario (variante más extras). <paramref name="VarianteId"/> sólo sirve para nombrar el platillo.
/// </summary>
public sealed record CambioCierre(Guid VarianteId, bool Quitada, decimal? PrecioAnterior, decimal? PrecioNuevo);

/// <summary>
/// Registra el pedido confirmado por WhatsApp (025, diseño: pasos 1–8). Orden: pedido con la clave <c>carritoId</c>
/// (<c>YaRegistrado</c>) → carrito vigente en <c>ResumenMostrado</c> con esa versión (<c>NoVigente</c>) → margen de
/// cierre (<c>Cerrado</c>) → aviso de privacidad (<c>SinAviso</c>) → límite de 3 pedidos <c>WhatsAppBot</c> por hora
/// (<c>Limite</c>) → <see cref="ValidadorPedido"/> con los precios mostrados (<c>Cambios</c>) → transacción (número,
/// pedido confirmado, consentimiento, trabajos de impresión, baja quitada, carrito borrado) → avisos (<c>Registrado</c>).
/// </summary>
/// <remarks>
/// La respuesta <c>Cambios</c> modifica el carrito sin guardarlo: lo guarda quien atiende el mensaje. El registro sólo
/// lleva el id del pedido (Art. 1.5).
/// </remarks>
/// <exception cref="SucursalNoDisponibleException">La sucursal del contexto no existe.</exception>
public sealed class CerrarPedidoWhatsAppHandler(
    IContextoSucursal contextoSucursal,
    ISucursalRepository sucursales,
    AtencionWhatsApp atencion,
    IProveedorAvisoPrivacidad avisos,
    ConstructorMenuOfrecido constructorMenu,
    IPedidoRepository pedidos,
    IConsentimientoRepository consentimientos,
    CreadorTrabajosImpresion trabajosImpresion,
    IBajaAvisosRepository bajas,
    ICarritoWhatsAppRepository carritos,
    AvisosPedidoConfirmado avisosConfirmado,
    IReloj reloj,
    ILogger<CerrarPedidoWhatsAppHandler> logger)
    : IRequestHandler<CerrarPedidoWhatsAppCommand, ResultadoCierreWhatsApp>
{
    /// <summary>Pedidos <c>WhatsAppBot</c> del teléfono en la sucursal, en la última hora, a partir de los cuales se rechaza (RF-16).</summary>
    public const int MaximoPorHora = 3;

    public static readonly TimeSpan VentanaLimite = TimeSpan.FromHours(1);

    public async Task<ResultadoCierreWhatsApp> Handle(CerrarPedidoWhatsAppCommand request, CancellationToken cancellationToken)
    {
        var sucursal = contextoSucursal.SucursalId is { } id ? await sucursales.ObtenerPorIdAsync(id, cancellationToken) : null;
        if (sucursal is null)
        {
            throw new SucursalNoDisponibleException();
        }

        // 1. Reintento tras registrar (RF-10, RNF-05).
        var existente = await pedidos.ObtenerPorClaveAsync(sucursal.Id, request.CarritoId, cancellationToken);
        if (existente is not null)
        {
            return new ResultadoCierreWhatsApp.YaRegistrado(existente);
        }

        // 2. Resumen vigente (RF-11).
        var ahora = reloj.Ahora;
        var carrito = await carritos.ObtenerAsync(request.Telefono, cancellationToken);
        if (carrito is null || !carrito.EstaVigente(ahora) || carrito.Id != request.CarritoId
            || carrito.PasoCierre != PasoCierreWhatsApp.ResumenMostrado || carrito.VersionResumen != request.Version)
        {
            return new ResultadoCierreWhatsApp.NoVigente();
        }

        // 3. Margen de cierre (RF-14).
        if (!await atencion.AceptaPedidosAsync(sucursal, ahora, cancellationToken))
        {
            return new ResultadoCierreWhatsApp.Cerrado(
                await atencion.MensajeCerradoAsync(sucursal, ahora, cancellationToken)
                ?? $"{CalculadoraEstadoAtencion.MensajeSinApertura}.");
        }

        // 4. Aviso de privacidad (RF-15); el slug no distingue mayúsculas, como en la web.
        var aviso = await avisos.ObtenerAsync(request.SlugRestaurante.Trim().ToLowerInvariant(), cancellationToken);
        if (aviso is null)
        {
            return new ResultadoCierreWhatsApp.SinAviso();
        }

        // 5. Límite por hora (RF-16).
        var recientes = await pedidos.ContarDeCanalDesdeAsync(
            carrito.Telefono, CanalPedido.WhatsAppBot, ahora - VentanaLimite, cancellationToken);
        if (recientes >= MaximoPorHora)
        {
            return new ResultadoCierreWhatsApp.Limite();
        }

        // 6. Precios y disponibilidad con el precio mostrado (RF-06, RF-13).
        var lineas = carrito.Lineas.ToList();
        var menu = await constructorMenu.ConstruirAsync(cancellationToken);
        // Sin precio mostrado (no debería pasar en ResumenMostrado) la línea siempre cuenta como cambio de precio.
        var solicitadas = lineas
            .Select(l => new LineaSolicitada(l.VarianteId, l.OpcionIds, l.Cantidad, l.PrecioMostrado ?? decimal.MinusOne))
            .ToList();
        var validacion = ValidadorPedido.Validar(menu, solicitadas);
        if (validacion.Cambios.Count > 0)
        {
            return AplicarCambios(carrito, lineas, validacion.Cambios);
        }

        // 7. Registro. EnTransaccionAsync desengancha lo pendiente del contexto, que el bot comparte (conversación
        // nueva, espera borrada): se confirma antes (Foco 1).
        await pedidos.GuardarCambiosAsync(cancellationToken);
        var zona = TimeZoneInfo.FindSystemTimeZoneById(sucursal.ZonaHoraria);
        var fechaLocal = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(ahora, zona).DateTime);
        (Pedido Pedido, bool HayTrabajos) registrado;
        var intento = 0;
        try
        {
            // La transacción puede reejecutarse ante un fallo transitorio: todo se crea (y se quita) en cada intento.
            registrado = await pedidos.EnTransaccionAsync(async ct =>
            {
                var aBorrar = intento++ == 0 ? carrito : await CarritoParaReintentoAsync(carrito, ct);
                var numero = await pedidos.SiguienteNumeroAsync(sucursal.Id, fechaLocal, ct);
                var pedido = Pedido.Crear(
                    sucursal.RestauranteId, sucursal.Id, numero, fechaLocal, CanalPedido.WhatsAppBot,
                    carrito.NombreCliente!, carrito.Telefono, validacion.Lineas, carrito.Id, ahora);
                pedido.Confirmar();
                pedidos.Agregar(pedido);
                consentimientos.Agregar(Consentimiento.Crear(
                    sucursal.RestauranteId, sucursal.Id, pedido.Id, carrito.Telefono, aviso.Version!,
                    CanalPedido.WhatsAppBot, ahora));
                var trabajos = await trabajosImpresion.AgregarAsync(pedido, ct);
                // 023/RF-23: el consentimiento reactiva los avisos de esa sucursal (misma transacción).
                await bajas.QuitarAsync(sucursal.Id, carrito.Telefono, ct);
                if (aBorrar is not null)
                {
                    carritos.Quitar(aBorrar);
                }

                await pedidos.GuardarCambiosAsync(ct);
                return (pedido, trabajos.Count > 0);
            }, cancellationToken);
        }
        catch (PedidoDuplicadoException)
        {
            // Otra atención con la misma clave ganó la carrera: se responde con su pedido.
            var ganador = await pedidos.ObtenerPorClaveAsync(sucursal.Id, request.CarritoId, cancellationToken)
                ?? throw new PedidoDuplicadoException();
            return new ResultadoCierreWhatsApp.YaRegistrado(ganador);
        }

        logger.LogInformation("Pedido {PedidoId} registrado por WhatsApp", registrado.Pedido.Id);

        // 8. Avisos tras guardar: un fallo no cambia la respuesta (RF-09).
        await avisosConfirmado.AvisarAsync(registrado.Pedido, registrado.HayTrabajos);
        return new ResultadoCierreWhatsApp.Registrado(registrado.Pedido);
    }

    /// <summary>
    /// Carrito a borrar en un reintento de la transacción. El intento anterior lo dejó desenganchado del contexto (sin su
    /// token de concurrencia) y borrarlo así chocaría siempre: se relee. Si ya no está (lo borró un intento confirmado o la
    /// purga) no hay nada que borrar; si cambió desde el resumen, el choque de concurrencia que habría dado el token.
    /// </summary>
    private async Task<CarritoWhatsApp?> CarritoParaReintentoAsync(CarritoWhatsApp leido, CancellationToken ct)
    {
        var actual = await carritos.ObtenerAsync(leido.Telefono, ct);
        if (actual is not null && (actual.Id != leido.Id || actual.PasoCierre != PasoCierreWhatsApp.ResumenMostrado
            || actual.VersionResumen != leido.VersionResumen))
        {
            throw new ConflictoConcurrenciaException(
                new InvalidOperationException("El carrito cambió entre intentos de la transacción del cierre."));
        }

        return actual;
    }

    /// <summary>Quita del carrito las líneas no disponibles (sin guardar) y lista todos los cambios (RF-13).</summary>
    private static ResultadoCierreWhatsApp.Cambios AplicarCambios(
        CarritoWhatsApp carrito, IReadOnlyList<LineaCarritoWhatsApp> lineas, IReadOnlyList<CambioPedido> cambios)
    {
        var lista = new List<CambioCierre>(cambios.Count);
        foreach (var cambio in cambios)
        {
            var linea = lineas[cambio.Indice];
            if (cambio.Tipo == "quitada")
            {
                lista.Add(new CambioCierre(linea.VarianteId, true, null, null));
                carrito.Quitar(linea.Id);
            }
            else
            {
                lista.Add(new CambioCierre(linea.VarianteId, false, linea.PrecioMostrado, cambio.PrecioNuevo));
            }
        }

        if (carrito.Lineas.Count == 0)
        {
            carrito.ReiniciarCierre();
        }

        return new ResultadoCierreWhatsApp.Cambios(lista, carrito);
    }
}
