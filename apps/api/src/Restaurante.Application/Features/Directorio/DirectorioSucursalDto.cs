namespace Restaurante.Application.Features.Directorio;

/// <summary>
/// Tarjeta pública del directorio; sólo estos siete campos salen de la API (008/RF-03). <c>AceptaPedidos</c>
/// (015/RF-17) es verdadero si la sucursal está abierta o cerró hace menos de 30 minutos.
/// </summary>
public sealed record DirectorioSucursalDto(
    string Nombre, string Slug, string Direccion, string WhatsApp, bool Abierta, string Estado, bool AceptaPedidos);
