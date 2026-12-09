using MediatR;

namespace Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;

/// <summary>Línea del pedido tal como llega del navegador; todo es anulable para que lo faltante lo valide FluentValidation.</summary>
public sealed record LineaPedidoComando(Guid? VarianteId, IReadOnlyList<Guid>? OpcionIds, int? Cantidad, decimal? PrecioUnitario);

/// <summary>
/// Registra un pedido web de la sucursal del contexto (015/RF-01). <c>Slug</c> es el del restaurante, para buscar su aviso
/// de privacidad; <c>TotalVisto</c> se ignora: el total lo calcula el servidor (015/RF-04).
/// </summary>
public sealed record RegistrarPedidoWebCommand(
    string Slug,
    string? Nombre,
    string? Telefono,
    bool? Consentimiento,
    Guid? ClaveIdempotencia,
    decimal? TotalVisto,
    IReadOnlyList<LineaPedidoComando>? Lineas) : IRequest<RegistroPedidoResultado>;

/// <summary><c>Creado</c> es falso cuando la clave de idempotencia ya había registrado el pedido (200 en lugar de 201).</summary>
public sealed record RegistroPedidoResultado(PedidoRegistradoDto Pedido, bool Creado);
