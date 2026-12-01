import { afterEach, describe, expect, it, vi } from 'vitest';
import type { MenuPublico } from './apiMenu';
import {
  MAXIMO_POR_LINEA,
  cambiarCantidad,
  conciliar,
  contarArticulos,
  guardarCarrito,
  leerCarrito,
  textoArticulos,
  totalEnCentavos,
} from './carrito';

afterEach(() => {
  vi.restoreAllMocks();
  sessionStorage.clear();
});

const menu: MenuPublico = {
  categorias: [
    {
      id: 'c1',
      nombre: 'Antojitos',
      platillos: [
        { id: 'p1', nombre: 'Tacos', descripcion: null, tipo: 'simple', varianteId: 'v1', precio: 50 },
        { id: 'p2', nombre: 'Pozole', descripcion: 'Rojo', tipo: 'configurable', precioDesde: 80, ingredientes: [], grupos: [], variantes: [] },
      ],
    },
    {
      id: 'c2',
      nombre: 'Bebidas',
      platillos: [{ id: 'p3', nombre: 'Agua', descripcion: null, tipo: 'simple', varianteId: 'v3', precio: 25.5 }],
    },
  ],
};

describe('carrito', () => {
  it('012/RF-12: suma exacta en centavos', () => {
    expect(totalEnCentavos([{ varianteId: 'a', nombre: 'A', precio: 33.33, cantidad: 3 }])).toBe(9999);
    const lineas = [1, 2, 3].map((i) => ({ varianteId: `v${i}`, nombre: `P${i}`, precio: 0.1, cantidad: 1 }));
    expect(totalEnCentavos(lineas)).toBe(30);
    expect(contarArticulos([{ varianteId: 'a', nombre: 'A', precio: 1, cantidad: 3 }, ...lineas])).toBe(6);
    expect(textoArticulos(1)).toBe('1 artículo');
    expect(textoArticulos(2)).toBe('2 artículos');
  });

  it('012/RF-11: cambiarCantidad no baja de 0 ni sube de 99', () => {
    expect(MAXIMO_POR_LINEA).toBe(99);
    expect(cambiarCantidad({}, 'v1', 1)).toEqual({ v1: 1 });
    expect(cambiarCantidad({ v1: 2 }, 'v1', -5)).toEqual({});
    expect(cambiarCantidad({ v1: 2, v2: 1 }, 'v1', 0)).toEqual({ v2: 1 });
    expect(cambiarCantidad({ v1: 98 }, 'v1', 150)).toEqual({ v1: 99 });
    const original = { v1: 2 };
    cambiarCantidad(original, 'v1', 3);
    expect(original).toEqual({ v1: 2 });
  });

  it('012/RF-14: el carrito se guarda por sucursal', () => {
    guardarCarrito('rest', 'centro', { v1: 2 });
    expect(leerCarrito('rest', 'centro')).toEqual({ v1: 2 });
    expect(leerCarrito('rest', 'norte')).toEqual({});
    expect(sessionStorage.getItem('carrito:rest:centro')).toBe('{"v1":2}');
  });

  it('012/RF-14: JSON roto o cantidades fuera de rango se ignoran', () => {
    sessionStorage.setItem('carrito:rest:centro', '{roto');
    expect(leerCarrito('rest', 'centro')).toEqual({});
    sessionStorage.setItem('carrito:rest:centro', '[1,2]');
    expect(leerCarrito('rest', 'centro')).toEqual({});
    sessionStorage.setItem(
      'carrito:rest:centro',
      JSON.stringify({ a: 0, b: 150, c: 'x', d: 1.5, e: -1, f: null, g: 3, h: 99 }),
    );
    expect(leerCarrito('rest', 'centro')).toEqual({ g: 3, h: 99 });
  });

  it('012/RF-14: un sessionStorage que lanza da un carrito vacío sin error', () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('bloqueado');
    });
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('bloqueado');
    });
    expect(leerCarrito('rest', 'centro')).toEqual({});
    expect(() => guardarCarrito('rest', 'centro', { v1: 1 })).not.toThrow();
  });

  it('012/RF-14: guardar un carrito vacío quita la clave', () => {
    guardarCarrito('rest', 'centro', { v1: 1 });
    guardarCarrito('rest', 'centro', {});
    expect(sessionStorage.getItem('carrito:rest:centro')).toBeNull();
  });

  it('012/RF-15: conciliar quita lo que ya no es simple o no está a la venta y toma nombre y precio del menú', () => {
    const { lineas, quitadas } = conciliar({ v3: 2, v1: 1, vAgotada: 4 }, menu);
    expect(lineas).toEqual([
      { varianteId: 'v1', nombre: 'Tacos', precio: 50, cantidad: 1 },
      { varianteId: 'v3', nombre: 'Agua', precio: 25.5, cantidad: 2 },
    ]);
    expect(quitadas).toEqual(['vAgotada']);
    expect(conciliar({}, menu)).toEqual({ lineas: [], quitadas: [] });
  });
});
