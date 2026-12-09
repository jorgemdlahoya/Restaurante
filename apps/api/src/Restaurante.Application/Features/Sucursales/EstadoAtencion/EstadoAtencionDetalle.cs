namespace Restaurante.Application.Features.Sucursales.EstadoAtencion;

/// <summary>
/// Estado de atención con la próxima apertura desglosada (008/RF-02). <c>DiaApertura</c> y <c>HoraApertura</c>
/// son nulos si la sucursal está abierta o si no abre dentro de <see cref="CalculadoraEstadoAtencion.DiasDeBusqueda"/> días.
/// <c>AceptaPedidos</c> (015/RF-17) sólo lo rellena <see cref="ObtenerDetalleEstadoHandler"/>: abierta ahora o dentro del margen de cierre.
/// </summary>
public sealed record EstadoAtencionDetalle(bool Abierta, string? DiaApertura, string? HoraApertura, bool AceptaPedidos = false);
