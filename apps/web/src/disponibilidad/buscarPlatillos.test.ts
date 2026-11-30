import { describe, expect, it } from 'vitest';
import type { DisponibilidadCategoria } from './api';
import { filtrarPorNombre, normalizar } from './buscarPlatillos';

const platillo = (id: string, nombre: string) => ({ id, nombre, agotado: false, variantes: [] });

const CATEGORIAS: DisponibilidadCategoria[] = [
  { id: 'c1', nombre: 'Pozoles', platillos: [platillo('p1', 'Pozole Rojo'), platillo('p2', 'Pózole verde')] },
  { id: 'c2', nombre: 'Bebidas', platillos: [platillo('p3', 'Agua de horchata')] },
];

describe('buscarPlatillos', () => {
  it.each([
    ['Pózole', 'pozole'],
    ['  ÁGUA ', 'agua'],
    ['Piña', 'pina'],
  ])('010/RF-12: normaliza mayúsculas y acentos (%j)', (texto, esperado) => {
    expect(normalizar(texto)).toBe(esperado);
  });

  it('010/RF-12: conserva la categoría de cada coincidencia', () => {
    const resultado = filtrarPorNombre(CATEGORIAS, 'POZOLE');
    expect(resultado.map((c) => c.nombre)).toEqual(['Pozoles']);
    expect(resultado[0].platillos.map((p) => p.nombre)).toEqual(['Pozole Rojo', 'Pózole verde']);
  });

  it('010/RF-12: sin texto devuelve todo y sin coincidencias nada', () => {
    expect(filtrarPorNombre(CATEGORIAS, '  ')).toBe(CATEGORIAS);
    expect(filtrarPorNombre(CATEGORIAS, 'xyz')).toEqual([]);
  });
});
