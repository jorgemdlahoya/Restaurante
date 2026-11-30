import { describe, expect, it } from 'vitest';
import { avisoIncompleto, formatearCostoExtra } from './avisoGrupo';

describe('avisoIncompleto', () => {
  it.each([
    [2, 1, 'Este grupo pide elegir 2 y sólo tiene 1 opción activa: no se muestra a los clientes.'],
    [0, 0, 'Este grupo pide elegir 1 y sólo tiene 0 opciones activas: no se muestra a los clientes.'],
    [3, 2, 'Este grupo pide elegir 3 y sólo tiene 2 opciones activas: no se muestra a los clientes.'],
  ])('011/RF-15: texto del aviso de grupo incompleto (mínimo %i, activas %i)', (minimo, activas, esperado) => {
    expect(avisoIncompleto(minimo, activas)).toBe(esperado);
  });
});

describe('formatearCostoExtra', () => {
  it('011/RF-15: Sin costo para 0 y formato de pesos para el resto', () => {
    expect(formatearCostoExtra(0)).toBe('Sin costo');
    expect(formatearCostoExtra(10.5)).toBe('$10.50');
    expect(formatearCostoExtra(99999.99)).toBe('$99,999.99');
  });
});
