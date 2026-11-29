import { describe, expect, it } from 'vitest';
import { formatearPrecio, leerPrecio } from './precio';

describe('precio', () => {
  it.each<[string, number | null]>([
    ['45', 45],
    [' 45.5 ', 45.5],
    ['0', 0],
    ['99999.99', 99999.99],
    ['1.005', null],
    ['-1', null],
    ['100000', null],
    ['abc', null],
    ['', null],
    ['45,50', null],
  ])('007/RF-17: lee y formatea precios (leer %j)', (texto, esperado) => {
    expect(leerPrecio(texto)).toBe(esperado);
  });

  it('007/RF-17: lee y formatea precios (formato)', () => {
    expect(formatearPrecio(1234.5)).toBe('$1,234.50');
    expect(formatearPrecio(45.5)).toBe('$45.50');
  });
});
