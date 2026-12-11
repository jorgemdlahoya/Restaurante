import { describe, expect, it } from 'vitest';
import { MOTIVOS_CANCELACION } from './presentacion';

describe('presentacion', () => {
  it('018/RF-02: MOTIVOS_CANCELACION tiene los cinco motivos en orden con sus textos', () => {
    expect(MOTIVOS_CANCELACION).toEqual([
      { valor: 'IngredienteAgotado', texto: 'Se agotó un ingrediente' },
      { valor: 'PedidoCliente', texto: 'El cliente lo pidió' },
      { valor: 'Duplicado', texto: 'Pedido duplicado' },
      { valor: 'SucursalNoAtiende', texto: 'La sucursal no puede atenderlo' },
      { valor: 'Otro', texto: 'Otro' },
    ]);
  });
});
