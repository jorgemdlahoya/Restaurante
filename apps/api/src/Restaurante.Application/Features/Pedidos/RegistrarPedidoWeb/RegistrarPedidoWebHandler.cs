using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Pedidos.Verificacion;
using Restaurante.Application.Features.Sucursales.EstadoAtencion;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;

/// <summary>
/// Registra el pedido web. Orden de comprobaciones: sucursal activa (404) → idempotencia (200 con el pedido, sin
/// enviar otro código) → margen de cierre (409) → aviso vigente (409) → límite de códigos por teléfono (429) →
/// <see cref="ValidadorPedido"/> (409 de cambios) → transacción (número, pedido, consentimiento, verificación) →
/// envío del código → 201. El total del navegador se ignora (015/RF-04).
/// </summary>
/// <exception cref="SucursalNoDisponibleException">La sucursal del contexto no existe o está inactiva.</exception>
/// <exception cref="ConflictoException">La sucursal está cerrada fuera del margen, o no hay aviso de privacidad válido.</exception>
/// <exception cref="DemasiadasSolicitudesException">El teléfono ya recibió el máximo de códigos en la última hora.</exception>
/// <exception cref="PedidoCambiadoException">El menú cambió desde que el cliente armó el pedido.</exception>
public sealed class RegistrarPedidoWebHandler(
    ISucursalRepository sucursales,
    ICierreTemporalRepository cierres,
    IContextoSucursal contextoSucursal,
    IReloj reloj,
    IProveedorAvisoPrivacidad avisos,
    ConstructorMenuOfrecido constructorMenu,
    IPedidoRepository pedidos,
    IConsentimientoRepository consentimientos,
    IBajaAvisosRepository bajas,
    IVerificacionPedidoRepository verificaciones,
    ServicioCodigoPedido servicioCodigo,
    OpcionesVerificacion opciones)
    : IRequestHandler<RegistrarPedidoWebCommand, RegistroPedidoResultado>
{
    public async Task<RegistroPedidoResultado> Handle(RegistrarPedidoWebCommand request, CancellationToken cancellationToken)
    {
        var sucursal = contextoSucursal.SucursalId is { } id ? await sucursales.ObtenerPorIdAsync(id, cancellationToken) : null;
        if (sucursal is null || !sucursal.Activa)
        {
            throw new SucursalNoDisponibleException();
        }

        var clave = request.ClaveIdempotencia!.Value;
        var existente = await pedidos.ObtenerPorClaveAsync(sucursal.Id, clave, cancellationToken);
        if (existente is not null)
        {
            return await RepetidoAsync(existente, cancellationToken);
        }

        var ahora = reloj.Ahora;
        var zona = TimeZoneInfo.FindSystemTimeZoneById(sucursal.ZonaHoraria);
        await ComprobarMargenDeCierreAsync(ahora, zona, cancellationToken);

        // Mismo criterio que el aviso público: el slug no distingue mayúsculas.
        var aviso = await avisos.ObtenerAsync(request.Slug.Trim().ToLowerInvariant(), cancellationToken)
            ?? throw new ConflictoException(MensajesPedido.AvisoNoDisponible);

        var telefono = TelefonoMexico.Normalizar(request.Telefono)!;
        // Antes de validar el menú y sin escribir nada (016/RF-11).
        await servicioCodigo.ComprobarLimiteAsync(telefono, ahora, cancellationToken);

        var menu = await constructorMenu.ConstruirAsync(cancellationToken);
        var solicitadas = request.Lineas!
            .Select(l => new LineaSolicitada(l.VarianteId!.Value, l.OpcionIds ?? [], l.Cantidad!.Value, l.PrecioUnitario!.Value))
            .ToList();
        var validacion = ValidadorPedido.Validar(menu, solicitadas);
        if (validacion.Cambios.Count > 0)
        {
            throw new PedidoCambiadoException(validacion.Cambios, validacion.Total);
        }

        var nombre = NombreCliente.Normalizar(request.Nombre!);
        var fechaLocal = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(ahora, zona).DateTime);
        var codigo = CodigoVerificacion.Generar();

        (Pedido Pedido, VerificacionPedido Verificacion) registrado;
        try
        {
            // La transacción puede reejecutarse ante un fallo transitorio: todo se crea dentro, en cada intento.
            registrado = await pedidos.EnTransaccionAsync(async ct =>
            {
                var numero = await pedidos.SiguienteNumeroAsync(sucursal.Id, fechaLocal, ct);
                var pedido = Pedido.Crear(
                    sucursal.RestauranteId, sucursal.Id, numero, fechaLocal, CanalPedido.Web, nombre, telefono,
                    validacion.Lineas, clave, ahora);
                pedidos.Agregar(pedido);
                consentimientos.Agregar(Consentimiento.Crear(
                    sucursal.RestauranteId, sucursal.Id, pedido.Id, telefono, aviso.Version!, CanalPedido.Web, ahora));
                var verificacion = VerificacionPedido.Crear(
                    sucursal.RestauranteId, sucursal.Id, pedido.Id, codigo, ahora, pedido.LimiteConfirmacion);
                verificaciones.Agregar(verificacion);
                // 023/RF-23: el consentimiento del pedido web reactiva los avisos de esa sucursal (misma transacción).
                await bajas.QuitarAsync(sucursal.Id, telefono, ct);
                await pedidos.GuardarCambiosAsync(ct);
                return (pedido, verificacion);
            }, cancellationToken);
        }
        catch (PedidoDuplicadoException)
        {
            // Otra petición con la misma clave ganó la carrera: se devuelve su pedido, como una repetición.
            var ganador = await pedidos.ObtenerPorClaveAsync(sucursal.Id, clave, cancellationToken)
                ?? throw new PedidoDuplicadoException();
            return await RepetidoAsync(ganador, cancellationToken);
        }

        // Tras guardar: un fallo del envío no deshace el pedido (016/RF-03). Con el pedido ya confirmado, el envío y su
        // anotación no dependen de la petición: si el cliente corta la conexión, el resultado igual queda registrado y
        // un reintento con la misma clave no recibe un codigoEnviado falso.
        var enviado = await servicioCodigo.EnviarAsync(
            registrado.Pedido, codigo, registrado.Verificacion, CancellationToken.None);
        return new RegistroPedidoResultado(
            Convertir(registrado.Pedido, enviado, opciones.ModoPruebas ? codigo : null), true);
    }

    /// <summary>
    /// Respuesta de una clave ya registrada: no genera ni envía otro código, ni cuenta para el límite; el código sólo
    /// está guardado como hash, así que nunca lleva <c>codigoPrueba</c> (016/RF-02).
    /// </summary>
    private async Task<RegistroPedidoResultado> RepetidoAsync(Pedido pedido, CancellationToken ct)
    {
        var verificacion = await verificaciones.ObtenerPorPedidoAsync(pedido.Id, ct);
        var enviado = verificacion is not null && !verificacion.UltimoEnvioFallido;
        return new RegistroPedidoResultado(Convertir(pedido, enviado, null), false);
    }

    /// <summary>Se acepta si la sucursal está abierta ahora o lo estaba hace <see cref="MargenCierre.Margen"/> (015/RF-11).</summary>
    private async Task ComprobarMargenDeCierreAsync(DateTimeOffset ahora, TimeZoneInfo zona, CancellationToken ct)
    {
        var horario = await sucursales.ObtenerHorarioAsync(ct);
        // Los cierres que terminaron dentro del margen cuentan para saber si hace 30 minutos estaba abierta.
        var vigentes = await cierres.ListarDesdeAsync(ahora - MargenCierre.Margen, ct);

        if (!CalculadoraEstadoAtencion.AceptaPedidos(ahora, zona, horario, vigentes))
        {
            var estado = CalculadoraEstadoAtencion.Calcular(ahora, zona, horario, vigentes);
            throw new ConflictoException(estado.Mensaje ?? CalculadoraEstadoAtencion.MensajeSinApertura);
        }
    }

    private static PedidoRegistradoDto Convertir(Pedido pedido, bool codigoEnviado, string? codigoPrueba) =>
        new(pedido.Id, pedido.Numero, pedido.Estado.ToString(), pedido.Total, codigoEnviado, codigoPrueba);
}
