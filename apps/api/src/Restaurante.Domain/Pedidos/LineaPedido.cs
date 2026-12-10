namespace Restaurante.Domain.Pedidos;

/// <summary>Línea de un pedido con nombres y precios copiados al momento de pedir (015/RF-05).</summary>
public sealed class LineaPedido
{
    private readonly List<OpcionLineaPedido> _opciones = new();

    // Requerido por EF Core.
    private LineaPedido()
    {
        NombrePlatillo = string.Empty;
        NombreVariante = string.Empty;
    }

    private LineaPedido(int orden, LineaValidada linea)
    {
        Orden = orden;
        PlatilloId = linea.Variante.PlatilloId;
        VarianteId = linea.Variante.Id;
        NombrePlatillo = linea.Variante.NombrePlatillo;
        NombreVariante = linea.Variante.NombreVariante;
        PrecioUnitario = linea.PrecioUnitario;
        Cantidad = linea.Cantidad;
        Subtotal = linea.PrecioUnitario * linea.Cantidad;
        _opciones.AddRange(linea.Opciones.Select((o, i) => OpcionLineaPedido.Desde(o, i)));
    }

    public int Orden { get; private set; }
    public Guid PlatilloId { get; private set; }
    public Guid VarianteId { get; private set; }
    public string NombrePlatillo { get; private set; }
    public string NombreVariante { get; private set; }
    public decimal PrecioUnitario { get; private set; }
    public int Cantidad { get; private set; }
    public decimal Subtotal { get; private set; }
    public IReadOnlyList<OpcionLineaPedido> Opciones => _opciones;

    internal static LineaPedido Desde(int orden, LineaValidada linea) => new(orden, linea);
}
