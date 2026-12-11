using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Impresion;

namespace Restaurante.Application.Tests.Dobles;

/// <summary>
/// Repositorio en memoria que emula el filtro de EF: sólo ve las impresoras de la sucursal del contexto y no dadas
/// de baja. <see cref="Dispositivos"/> expone el almacén completo.
/// </summary>
public sealed class DispositivosImpresionEnMemoria(IContextoSucursal contexto) : IDispositivoImpresionRepository
{
    public List<DispositivoImpresion> Dispositivos { get; } = new();

    public int GuardadosLlamados { get; private set; }

    private IEnumerable<DispositivoImpresion> Visibles =>
        Dispositivos.Where(d => d.SucursalId == contexto.SucursalId && d.EliminadaEn is null);

    public Task<IReadOnlyList<DispositivoImpresion>> ListarAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<DispositivoImpresion>>(Visibles.ToList());

    public Task<DispositivoImpresion?> ObtenerPorIdAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(Visibles.FirstOrDefault(d => d.Id == id));

    public Task<bool> ExisteNombreAsync(string nombre, Guid? excepto, CancellationToken ct) =>
        Task.FromResult(Visibles.Any(d =>
            d.Id != excepto && string.Equals(d.Nombre, nombre.Trim(), StringComparison.OrdinalIgnoreCase)));

    public Task<DispositivoImpresion?> ObtenerPorHuellaAsync(string huella, CancellationToken ct) =>
        Task.FromResult(Visibles.FirstOrDefault(d => d.HuellaCodigo == huella));

    public Task<EstacionImpresion> EstacionesAtendidasAsync(Guid sucursalId, CancellationToken ct) =>
        Task.FromResult(Dispositivos
            .Where(d => d.SucursalId == sucursalId && d.EliminadaEn is null)
            .Aggregate(EstacionImpresion.Ninguna, (acc, d) => acc | d.Estaciones));

    public void Agregar(DispositivoImpresion dispositivo) => Dispositivos.Add(dispositivo);

    public Task GuardarCambiosAsync(CancellationToken ct)
    {
        GuardadosLlamados++;
        return Task.CompletedTask;
    }
}
