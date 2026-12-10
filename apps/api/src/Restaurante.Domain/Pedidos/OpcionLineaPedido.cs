namespace Restaurante.Domain.Pedidos;

/// <summary>Opción elegida en una línea, con el nombre y el precio extra tal como estaban al pedir (015/RF-05).</summary>
public sealed class OpcionLineaPedido
{
    // Requerido por EF Core.
    private OpcionLineaPedido()
    {
        NombreGrupo = string.Empty;
        NombreOpcion = string.Empty;
    }

    private OpcionLineaPedido(int orden, Guid opcionId, string nombreGrupo, string nombreOpcion, decimal precioExtra)
    {
        Orden = orden;
        OpcionId = opcionId;
        NombreGrupo = nombreGrupo;
        NombreOpcion = nombreOpcion;
        PrecioExtra = precioExtra;
    }

    /// <summary>Posición de la opción dentro de su línea, para devolverlas en el orden en que se guardaron (017/RF-01).</summary>
    public int Orden { get; private set; }
    public Guid OpcionId { get; private set; }
    public string NombreGrupo { get; private set; }
    public string NombreOpcion { get; private set; }
    public decimal PrecioExtra { get; private set; }

    internal static OpcionLineaPedido Desde(OpcionOfrecida opcion, int orden) =>
        new(orden, opcion.Id, opcion.NombreGrupo, opcion.Nombre, opcion.PrecioExtra);
}
