namespace Restaurante.Application.Features.Tablero.Cancelacion;

/// <summary>Motivos que Caja elige al cancelar un pedido (018/RF-02, RF-04).</summary>
public enum MotivoCancelacion
{
    IngredienteAgotado,
    PedidoCliente,
    Duplicado,
    SucursalNoAtiende,
    Otro,
}
