using Restaurante.Domain.Impresion;

namespace Restaurante.Application.Features.Impresion;

/// <summary>Trabajo de impresión tal como lo ve el teléfono; <c>Estacion</c> y <c>Estado</c> van por nombre.</summary>
public sealed record TrabajoImpresionDto(
    Guid Id, Guid PedidoId, int NumeroOrden, string Estacion, string Estado, int Intentos)
{
    public static TrabajoImpresionDto Desde(TrabajoImpresion t) =>
        new(t.Id, t.PedidoId, t.NumeroOrden, t.Estacion.ToString(), t.Estado.ToString(), t.Intentos);
}

public static class MensajesColaImpresion
{
    public const string NoEncontrado = "Trabajo de impresión no encontrado";
    public const string ImpresoObligatorio = "Indica si el trabajo se imprimió";
}
