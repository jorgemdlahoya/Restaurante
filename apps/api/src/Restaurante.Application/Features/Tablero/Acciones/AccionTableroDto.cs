namespace Restaurante.Application.Features.Tablero.Acciones;

/// <summary>Resultado de una acción del tablero: estado y pago vigentes del pedido (017/RF-06, RF-13).</summary>
public sealed record AccionTableroDto(Guid Id, string Estado, bool Pagado, DateTimeOffset? PagadoEn);
