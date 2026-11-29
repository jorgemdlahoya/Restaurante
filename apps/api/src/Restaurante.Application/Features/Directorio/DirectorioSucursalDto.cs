namespace Restaurante.Application.Features.Directorio;

/// <summary>Tarjeta pública del directorio; sólo estos seis campos salen de la API (008/RF-03).</summary>
public sealed record DirectorioSucursalDto(string Nombre, string Slug, string Direccion, string WhatsApp, bool Abierta, string Estado);
