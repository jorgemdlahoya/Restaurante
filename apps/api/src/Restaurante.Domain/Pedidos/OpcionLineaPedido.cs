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

    private OpcionLineaPedido(Guid opcionId, string nombreGrupo, string nombreOpcion, decimal precioExtra)
    {
        OpcionId = opcionId;
        NombreGrupo = nombreGrupo;
        NombreOpcion = nombreOpcion;
        PrecioExtra = precioExtra;
    }

    public Guid OpcionId { get; private set; }
    public string NombreGrupo { get; private set; }
    public string NombreOpcion { get; private set; }
    public decimal PrecioExtra { get; private set; }

    internal static OpcionLineaPedido Desde(OpcionOfrecida opcion) =>
        new(opcion.Id, opcion.NombreGrupo, opcion.Nombre, opcion.PrecioExtra);
}
