namespace Restaurante.Application.Features.Tablero.ObtenerTableroCocina;

/// <summary>Tablero de Cocina: pedidos por preparar de la sucursal y su zona horaria (017/RF-01).</summary>
public sealed record TableroCocinaDto(string ZonaHoraria, IReadOnlyList<PedidoCocinaDto> Pedidos);

/// <summary>Pedido de Cocina; no lleva datos del cliente ni importes (017/RF-01).</summary>
public sealed record PedidoCocinaDto(
    Guid Id, int Numero, string Canal, string Estado, DateTimeOffset CreadoEn, IReadOnlyList<LineaCocinaDto> Lineas);

public sealed record LineaCocinaDto(
    int Cantidad, string NombrePlatillo, string NombreVariante, IReadOnlyList<OpcionCocinaDto> Opciones);

public sealed record OpcionCocinaDto(string NombreGrupo, string NombreOpcion);
