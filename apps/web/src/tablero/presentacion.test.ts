import { describe, expect, it } from 'vitest';
import { ErrorApi } from '../api/cliente';
import { mensajeDeReimpresion, MOTIVOS_CANCELACION } from './presentacion';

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

  it('030/RF-13: un 502 sin cuerpo (título vacío, sin detalle) da el texto genérico', () => {
    expect(mensajeDeReimpresion(new ErrorApi(502, '', undefined))).toBe('No se pudo reimprimir el ticket.');
  });

  it('030/RF-13: un 400 con título y sin detalle da el texto genérico', () => {
    expect(mensajeDeReimpresion(new ErrorApi(400, 'Datos inválidos'))).toBe('No se pudo reimprimir el ticket.');
  });

  it('030/RF-13: un 409 con detalle da el detalle', () => {
    expect(mensajeDeReimpresion(new ErrorApi(409, 'Conflicto', 'Ya hay un ticket de Cocina esperando impresión'))).toBe(
      'Ya hay un ticket de Cocina esperando impresión',
    );
  });
});
