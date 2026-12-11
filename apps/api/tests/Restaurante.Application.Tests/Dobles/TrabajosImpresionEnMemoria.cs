using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Impresion;

namespace Restaurante.Application.Tests.Dobles;

/// <summary>Repositorio en memoria de trabajos de impresión; <see cref="Trabajos"/> expone lo agregado.</summary>
public sealed class TrabajosImpresionEnMemoria : ITrabajoImpresionRepository
{
    public List<TrabajoImpresion> Trabajos { get; } = new();

    public Task<IReadOnlyList<TrabajoImpresion>> ListarPorEstacionesAsync(EstacionImpresion estaciones, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<TrabajoImpresion>>(
            [.. Trabajos.Where(t => t.Estado != EstadoTrabajoImpresion.Impreso && (t.Estacion & estaciones) != EstacionImpresion.Ninguna)]);

    public Task<TrabajoImpresion?> ObtenerPorIdAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(Trabajos.FirstOrDefault(t => t.Id == id));

    public void Agregar(TrabajoImpresion trabajo) => Trabajos.Add(trabajo);

    public Task GuardarCambiosAsync(CancellationToken ct) => Task.CompletedTask;
}

/// <summary>Creador de trabajos sin impresoras: para las pruebas que no tratan de la impresión.</summary>
public static class CreadorTrabajosImpresionDePrueba
{
    public static Restaurante.Application.Features.Impresion.CreadorTrabajosImpresion SinImpresoras(IReloj reloj) =>
        new(new DispositivosImpresionEnMemoria(new ContextoSucursalFalso(null)), new TrabajosImpresionEnMemoria(), reloj);
}
