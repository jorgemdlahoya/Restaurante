using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Sucursales;

namespace Restaurante.Application.Features.Sucursales.EstadoAtencion;

/// <summary>Insumos del cálculo de estado de atención de la sucursal del contexto.</summary>
internal sealed record InsumosEstadoAtencion(
    DateTimeOffset Ahora, TimeZoneInfo Zona, IReadOnlyList<HorarioDia> Horario, IReadOnlyList<CierreTemporal> Cierres);

/// <summary>Carga de horario, cierres vigentes y zona de la sucursal del contexto; la comparten 003 y 008.</summary>
internal static class CargadorEstadoAtencion
{
    /// <exception cref="SucursalNoDisponibleException">La sucursal del contexto no existe o está inactiva.</exception>
    public static async Task<InsumosEstadoAtencion> CargarAsync(
        ISucursalRepository sucursales, ICierreTemporalRepository cierres, IContextoSucursal contexto, IReloj reloj, CancellationToken ct,
        TimeSpan cierresDesdeAntes = default)
    {
        var sucursal = contexto.SucursalId is { } id ? await sucursales.ObtenerPorIdAsync(id, ct) : null;
        if (sucursal is null || !sucursal.Activa)
        {
            throw new SucursalNoDisponibleException();
        }

        var zona = TimeZoneInfo.FindSystemTimeZoneById(sucursal.ZonaHoraria);
        var horario = await sucursales.ObtenerHorarioAsync(ct);
        var vigentes = await cierres.ListarDesdeAsync(reloj.Ahora - cierresDesdeAntes, ct);
        return new InsumosEstadoAtencion(reloj.Ahora, zona, horario, vigentes);
    }
}
