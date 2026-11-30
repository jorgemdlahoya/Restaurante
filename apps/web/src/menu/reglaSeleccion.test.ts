import { describe, expect, it } from 'vitest';
import { avisoUso, erroresRegla, textoRegla, tipoGrupo } from './reglaSeleccion';

describe('reglaSeleccion', () => {
  it.each([
    [0, 1, 'Hasta 1'],
    [0, 3, 'Hasta 3'],
    [2, 2, 'Elige 2'],
    [1, 3, 'Elige 1 a 3'],
  ])('009/RF-19: textos de regla (%i, %i → %s)', (minimo, maximo, texto) => {
    expect(textoRegla(minimo, maximo)).toBe(texto);
  });

  it('009/RF-19: el tipo es Obligatorio sólo si el mínimo es mayor que 0', () => {
    expect(tipoGrupo(0)).toBe('Opcional');
    expect(tipoGrupo(1)).toBe('Obligatorio');
  });

  it.each([
    ['', '1', { minimo: 'El mínimo es obligatorio' }],
    ['0', '', { maximo: 'El máximo es obligatorio' }],
    ['-1', '1', { minimo: 'El mínimo debe estar entre 0 y 10' }],
    ['1.5', '2', { minimo: 'El mínimo debe estar entre 0 y 10' }],
    ['0', '0', { maximo: 'El máximo debe estar entre 1 y 10' }],
    ['0', '11', { maximo: 'El máximo debe estar entre 1 y 10' }],
    ['3', '2', { minimo: 'El mínimo no puede ser mayor que el máximo' }],
    ['0', '1', {}],
    [' 2 ', '2', {}],
    ['10', '10', {}],
  ])('009/RF-20: errores de regla del cliente (%j, %j)', (minimo, maximo, esperado) => {
    expect(erroresRegla(minimo, maximo)).toEqual(esperado);
  });

  it('009/RF-20: el aviso de uso va en singular y en plural', () => {
    expect(avisoUso(1)).toBe('Este grupo lo usa 1 platillo: el cambio aplica a todos.');
    expect(avisoUso(3)).toBe('Este grupo lo usan 3 platillos: el cambio aplica a todos.');
  });
});
