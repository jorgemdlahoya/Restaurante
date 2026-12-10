using MediatR;

namespace Restaurante.Application.Features.Tablero.Acciones;

/// <summary>Cocina inicia la preparación de un pedido Nuevo (017/RF-06).</summary>
public sealed record IniciarPreparacionCommand(Guid PedidoId) : IRequest<AccionTableroDto>;
