using Restaurante.Domain.Impresion;

namespace Restaurante.Application.Features.Impresion;

/// <summary>
/// Trabajo reclamado tal como lo recibe el teléfono: los campos de <see cref="TrabajoImpresionDto"/> más
/// <c>Ticket</c>, los bytes ESC/POS del ticket en base64 estándar con relleno (022/RF-01).
/// </summary>
public sealed record TrabajoReclamadoDto(
    Guid Id, Guid PedidoId, int NumeroOrden, string Estacion, string Estado, int Intentos, string Ticket)
{
    public static TrabajoReclamadoDto Desde(TrabajoImpresion t, byte[] ticket) =>
        new(t.Id, t.PedidoId, t.NumeroOrden, t.Estacion.ToString(), t.Estado.ToString(), t.Intentos,
            Convert.ToBase64String(ticket));
}
