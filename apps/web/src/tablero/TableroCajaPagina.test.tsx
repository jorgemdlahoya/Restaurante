import { describe, expect, it } from 'vitest';
import { textoAvisoCancelacion } from './TableroCajaPagina';

describe('textoAvisoCancelacion', () => {
  it('018/RF-12: con el aviso enviado dice que se avisó al cliente', () => {
    expect(textoAvisoCancelacion({ numero: 41, telefono: '5512345678', avisoEnviado: true })).toBe(
      'Pedido #41 cancelado. Se avisó al cliente.',
    );
  });

  it('018/RF-12: sin aviso pide llamar al teléfono del cliente', () => {
    expect(textoAvisoCancelacion({ numero: 41, telefono: '5512345678', avisoEnviado: false })).toBe(
      'Pedido #41 cancelado. No se pudo avisar al cliente: llámale al 5512345678.',
    );
  });
});
