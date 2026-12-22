using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Impresion;

namespace Restaurante.Application.Tests.Dobles;

/// <summary>Repositorio en memoria de trabajos de impresión; <see cref="Trabajos"/> expone lo agregado.</summary>
public sealed class TrabajosImpresionEnMemoria : ITrabajoImpresionRepository
{
    public List<TrabajoImpresion> Trabajos { get; } = new();

    /// <summary>Simula la carrera de 030/RF-09: el siguiente guardado choca con el índice de espera, una sola vez.</summary>
    public bool ChocarAlGuardar { get; set; }

    public Task<IReadOnlyList<TrabajoImpresion>> ListarPorEstacionesAsync(EstacionImpresion estaciones, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<TrabajoImpresion>>(
            [.. Trabajos.Where(t => t.Estado != EstadoTrabajoImpresion.Impreso && (t.Estacion & estaciones) != EstacionImpresion.Ninguna)]);

    public Task<TrabajoImpresion?> ObtenerPorIdAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(Trabajos.FirstOrDefault(t => t.Id == id));

    /// <summary>Veces que se leyeron los trabajos de un pedido.</summary>
    public int ConsultasPorPedido { get; private set; }

    public Task<IReadOnlyList<TrabajoImpresion>> ListarPorPedidoAsync(
        Guid pedidoId, EstacionImpresion estacion, CancellationToken ct)
    {
        ConsultasPorPedido++;
        return Task.FromResult<IReadOnlyList<TrabajoImpresion>>(
            [.. Trabajos.Where(t => t.PedidoId == pedidoId && t.Estacion == estacion)]);
    }

    public void Agregar(TrabajoImpresion trabajo) => Trabajos.Add(trabajo);

    public Task GuardarCambiosAsync(CancellationToken ct)
    {
        if (ChocarAlGuardar)
        {
            ChocarAlGuardar = false;
            return Task.FromException(new TrabajoEsperandoException());
        }

        return Task.CompletedTask;
    }
}

/// <summary>Creador de trabajos sin impresoras: para las pruebas que no tratan de la impresión.</summary>
public static class CreadorTrabajosImpresionDePrueba
{
    public static Restaurante.Application.Features.Impresion.CreadorTrabajosImpresion SinImpresoras(IReloj reloj) =>
        new(new DispositivosImpresionEnMemoria(new ContextoSucursalFalso(null)), new TrabajosImpresionEnMemoria(), reloj);
}
