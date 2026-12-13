using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Sucursales.EstadoAtencion;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Sucursales;

namespace Restaurante.Application.Features.WhatsApp.Bot;

/// <summary>
/// Atención de la sucursal para WhatsApp, compartida por el bot y el cierre del pedido (023/RF-11, 025/RF-14): el texto
/// de cerrado y la regla del margen de <see cref="MargenCierre.Margen"/> para terminar un pedido ya armado.
/// </summary>
/// <remarks>Usa el horario y los cierres de la sucursal del contexto.</remarks>
public sealed class AtencionWhatsApp(ISucursalRepository sucursales, ICierreTemporalRepository cierres)
{
    /// <summary>Texto de cerrado de la 023 («{mensaje}.»), o <c>null</c> si la sucursal está abierta ahora.</summary>
    public async Task<string?> MensajeCerradoAsync(Sucursal sucursal, DateTimeOffset ahora, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sucursal);
        var zona = TimeZoneInfo.FindSystemTimeZoneById(sucursal.ZonaHoraria);
        var horario = await sucursales.ObtenerHorarioAsync(ct);
        var vigentes = await cierres.ListarDesdeAsync(ahora, ct);
        var estado = CalculadoraEstadoAtencion.Calcular(ahora, zona, horario, vigentes);
        return estado.Abierta ? null : $"{estado.Mensaje ?? CalculadoraEstadoAtencion.MensajeSinApertura}.";
    }

    /// <summary>Si la sucursal está abierta ahora o lo estaba hace <see cref="MargenCierre.Margen"/> (015/RF-11).</summary>
    public async Task<bool> AceptaPedidosAsync(Sucursal sucursal, DateTimeOffset ahora, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sucursal);
        var zona = TimeZoneInfo.FindSystemTimeZoneById(sucursal.ZonaHoraria);
        var horario = await sucursales.ObtenerHorarioAsync(ct);
        // Los cierres que terminaron dentro del margen cuentan para saber si hace 30 minutos estaba abierta.
        var vigentes = await cierres.ListarDesdeAsync(ahora - MargenCierre.Margen, ct);
        return CalculadoraEstadoAtencion.AceptaPedidos(ahora, zona, horario, vigentes);
    }
}
