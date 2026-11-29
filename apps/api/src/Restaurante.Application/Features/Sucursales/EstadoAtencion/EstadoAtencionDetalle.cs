namespace Restaurante.Application.Features.Sucursales.EstadoAtencion;

/// <summary>
/// Estado de atención con la próxima apertura desglosada (008/RF-02). <c>DiaApertura</c> y <c>HoraApertura</c>
/// son nulos si la sucursal está abierta o si no abre dentro de <see cref="CalculadoraEstadoAtencion.DiasDeBusqueda"/> días.
/// </summary>
public sealed record EstadoAtencionDetalle(bool Abierta, string? DiaApertura, string? HoraApertura);
