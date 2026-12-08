using System.Globalization;
using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Sucursales.EstadoAtencion;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;

/// <summary>
/// Registra el pedido web. Orden de comprobaciones: sucursal activa (404) → idempotencia (200 con el pedido) →
/// margen de cierre (409) → aviso vigente (409) → <see cref="ValidadorPedido"/> (409 de cambios) → transacción
/// (número, pedido, consentimiento) → 201. El total del navegador se ignora (015/RF-04).
/// </summary>
/// <exception cref="SucursalNoDisponibleException">La sucursal del contexto no existe o está inactiva.</exception>
/// <exception cref="ConflictoException">La sucursal está cerrada fuera del margen, o no hay aviso de privacidad válido.</exception>
/// <exception cref="PedidoCambiadoException">El menú cambió desde que el cliente armó el pedido.</exception>
public sealed class RegistrarPedidoWebHandler(
    ISucursalRepository sucursales,
    ICierreTemporalRepository cierres,
    IContextoSucursal contextoSucursal,
    IReloj reloj,
    IProveedorAvisoPrivacidad avisos,
    ConstructorMenuOfrecido constructorMenu,
    IPedidoRepository pedidos,
    IConsentimientoRepository consentimientos)
    : IRequestHandler<RegistrarPedidoWebCommand, RegistroPedidoResultado>
{
    private const string EstadoInicial = nameof(EstadoPedido.PendienteConfirmacion);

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
            return new RegistroPedidoResultado(Convertir(existente), false);
        }

        var ahora = reloj.Ahora;
        var zona = TimeZoneInfo.FindSystemTimeZoneById(sucursal.ZonaHoraria);
        await ComprobarMargenDeCierreAsync(ahora, zona, cancellationToken);

        // Mismo criterio que el aviso público: el slug no distingue mayúsculas.
        var aviso = await avisos.ObtenerAsync(request.Slug.Trim().ToLowerInvariant(), cancellationToken)
            ?? throw new ConflictoException(MensajesPedido.AvisoNoDisponible);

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
        var telefono = TelefonoMexico.Normalizar(request.Telefono)!;
        var fechaLocal = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(ahora, zona).DateTime);

        try
        {
            // La transacción puede reejecutarse ante un fallo transitorio: todo se crea dentro, en cada intento.
            var registrado = await pedidos.EnTransaccionAsync(async ct =>
            {
                var numero = await pedidos.SiguienteNumeroAsync(sucursal.Id, fechaLocal, ct);
                var pedido = Pedido.Crear(
                    sucursal.RestauranteId, sucursal.Id, numero, fechaLocal, CanalPedido.Web, nombre, telefono,
                    validacion.Lineas, clave, ahora);
                pedidos.Agregar(pedido);
                consentimientos.Agregar(Consentimiento.Crear(
                    sucursal.RestauranteId, sucursal.Id, pedido.Id, telefono, aviso.Version!, CanalPedido.Web, ahora));
                await pedidos.GuardarCambiosAsync(ct);
                return Convertir(pedido);
            }, cancellationToken);
            return new RegistroPedidoResultado(registrado, true);
        }
        catch (PedidoDuplicadoException)
        {
            // Otra petición con la misma clave ganó la carrera: se devuelve su pedido.
            var ganador = await pedidos.ObtenerPorClaveAsync(sucursal.Id, clave, cancellationToken)
                ?? throw new PedidoDuplicadoException();
            return new RegistroPedidoResultado(Convertir(ganador), false);
        }
    }

    /// <summary>Se acepta si la sucursal está abierta ahora o lo estaba hace <see cref="MargenCierre.Margen"/> (015/RF-11).</summary>
    private async Task ComprobarMargenDeCierreAsync(DateTimeOffset ahora, TimeZoneInfo zona, CancellationToken ct)
    {
        var horario = await sucursales.ObtenerHorarioAsync(ct);
        // Los cierres que terminaron dentro del margen cuentan para saber si hace 30 minutos estaba abierta.
        var vigentes = await cierres.ListarDesdeAsync(ahora - MargenCierre.Margen, ct);

        var abiertaAhora = CalculadoraEstadoAtencion.CalcularDetalle(ahora, zona, horario, vigentes).Abierta;
        var abiertaHaceMargen = CalculadoraEstadoAtencion.CalcularDetalle(ahora - MargenCierre.Margen, zona, horario, vigentes).Abierta;
        if (!MargenCierre.Acepta(abiertaAhora, abiertaHaceMargen))
        {
            var estado = CalculadoraEstadoAtencion.Calcular(ahora, zona, horario, vigentes);
            throw new ConflictoException(estado.Mensaje ?? CalculadoraEstadoAtencion.MensajeSinApertura);
        }
    }

    private static PedidoRegistradoDto Convertir(Pedido pedido) =>
        new(pedido.Id, pedido.Numero, pedido.Estado.ToString(), pedido.Total);
}
