using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Impresion;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Impresion;

/// <summary>
/// Crea los trabajos de impresión de un pedido recién confirmado: uno por estación que atiende alguna impresora activa
/// de su sucursal, en el orden Mostrador, Cocina (021/RF-10, RF-11). Sin impresoras activas no crea ninguno.
/// Sólo agrega al contexto compartido: quien lo llama guarda junto con el pedido, en una sola transacción.
/// </summary>
public sealed class CreadorTrabajosImpresion(
    IDispositivoImpresionRepository dispositivos,
    ITrabajoImpresionRepository trabajos,
    IReloj reloj)
{
    private static readonly EstacionImpresion[] EnOrden = [EstacionImpresion.Mostrador, EstacionImpresion.Cocina];

    /// <summary>Agrega sin guardar los trabajos del pedido y devuelve los creados.</summary>
    public async Task<IReadOnlyList<TrabajoImpresion>> AgregarAsync(Pedido pedido, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var atendidas = await dispositivos.EstacionesAtendidasAsync(pedido.SucursalId, ct);
        var ahora = reloj.Ahora;
        var creados = new List<TrabajoImpresion>();
        foreach (var estacion in EnOrden)
        {
            if (!atendidas.HasFlag(estacion))
            {
                continue;
            }

            var trabajo = TrabajoImpresion.Crear(pedido, estacion, ahora);
            trabajos.Agregar(trabajo);
            creados.Add(trabajo);
        }

        return creados;
    }
}
