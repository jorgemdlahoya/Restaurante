import { afterEach, describe, expect, it, vi } from 'vitest';
import type { GrupoPublico, MenuPublico } from './apiMenu';
import {
  MAXIMO_POR_LINEA,
  agregarLinea,
  aplicarCambios,
  cambiarCantidadLinea,
  cantidadDePlatillo,
  claveLinea,
  conciliar,
  contarArticulos,
  guardarCarrito,
  leerCarrito,
  quitarLinea,
  textoArticulos,
  totalEnCentavos,
  type LineaPedido,
} from './carrito';

afterEach(() => {
  vi.restoreAllMocks();
  sessionStorage.clear();
});

const salsa: GrupoPublico = {
  id: 'g-salsa',
  nombre: 'Salsa',
  minimo: 1,
  maximo: 1,
  esObligatorio: true,
  opciones: [
    { id: 'o-roja', nombre: 'Roja', precioExtra: 0 },
    { id: 'o-verde', nombre: 'Verde', precioExtra: 0 },
  ],
};
const extras: GrupoPublico = {
  id: 'g-extras',
  nombre: 'Extras',
  minimo: 0,
  maximo: 2,
  esObligatorio: false,
  opciones: [
    { id: 'o-queso', nombre: 'Queso', precioExtra: 10 },
    { id: 'o-tocino', nombre: 'Tocino', precioExtra: 0 },
  ],
};

const menu: MenuPublico = {
  categorias: [
    {
      id: 'c1',
      nombre: 'Antojitos',
      platillos: [
        { id: 'p1', nombre: 'Tacos', descripcion: null, tipo: 'simple', varianteId: 'v1', precio: 50 },
        {
          id: 'p2',
          nombre: 'Pozole',
          descripcion: 'Rojo',
          tipo: 'configurable',
          precioDesde: 80,
          ingredientes: [],
          grupos: [salsa],
          variantes: [
            { id: 'v-ch', nombre: 'Chico', precio: 80, grupos: [] },
            { id: 'v-gde', nombre: 'Grande', precio: 100, grupos: [extras] },
          ],
        },
      ],
    },
    {
      id: 'c2',
      nombre: 'Bebidas',
      platillos: [{ id: 'p3', nombre: 'Agua', descripcion: null, tipo: 'simple', varianteId: 'v3', precio: 25.5 }],
    },
  ],
};

const pedido = (precioUnitarioCentavos: number, cantidad: number, id = 'a'): LineaPedido => ({
  clave: claveLinea(id, []),
  varianteId: id,
  opcionIds: [],
  cantidad,
  platilloId: 'p',
  nombre: 'A',
  configuracion: '',
  precioUnitarioCentavos,
});

describe('carrito', () => {
  it('012/RF-12: suma exacta en centavos', () => {
    expect(totalEnCentavos([pedido(3333, 3)])).toBe(9999);
    const lineas = [1, 2, 3].map((i) => pedido(10, 1, `v${i}`));
    expect(totalEnCentavos(lineas)).toBe(30);
    expect(contarArticulos([pedido(100, 3), ...lineas])).toBe(6);
    expect(textoArticulos(1)).toBe('1 artículo');
    expect(textoArticulos(2)).toBe('2 artículos');
  });

  it('012/RF-11: cambiarCantidadLinea no baja de 0 ni sube de 99', () => {
    expect(MAXIMO_POR_LINEA).toBe(99);
    const base = [{ varianteId: 'v1', opcionIds: [], cantidad: 2 }];
    expect(cambiarCantidadLinea(base, 'v1|', -5)).toEqual([]);
    expect(cambiarCantidadLinea([...base, { varianteId: 'v2', opcionIds: [], cantidad: 1 }], 'v1|', 0)).toEqual([
      { varianteId: 'v2', opcionIds: [], cantidad: 1 },
    ]);
    expect(cambiarCantidadLinea([{ varianteId: 'v1', opcionIds: [], cantidad: 98 }], 'v1|', 150)).toEqual([
      { varianteId: 'v1', opcionIds: [], cantidad: 99 },
    ]);
    cambiarCantidadLinea(base, 'v1|', 3);
    expect(base[0]?.cantidad).toBe(2);
  });

  it('012/RF-14: el carrito se guarda por sucursal', () => {
    const lineas = [{ varianteId: 'v1', opcionIds: [], cantidad: 2 }];
    guardarCarrito('rest', 'centro', lineas);
    expect(leerCarrito('rest', 'centro')).toEqual(lineas);
    expect(leerCarrito('rest', 'norte')).toEqual([]);
  });

  it('013/RF-11: convierte el formato de la 012 y guarda en v2', () => {
    sessionStorage.setItem('carrito:rest:centro', JSON.stringify({ v1: 2, v3: 1 }));
    const lineas = leerCarrito('rest', 'centro');
    expect(lineas).toEqual([
      { varianteId: 'v1', opcionIds: [], cantidad: 2 },
      { varianteId: 'v3', opcionIds: [], cantidad: 1 },
    ]);
    guardarCarrito('rest', 'centro', lineas);
    expect(JSON.parse(sessionStorage.getItem('carrito:rest:centro') ?? '')).toEqual({ v: 2, lineas });
  });

  it('013/RF-11: guarda las opciones ordenadas y las lee de vuelta', () => {
    guardarCarrito('rest', 'centro', [{ varianteId: 'v-gde', opcionIds: ['o-roja', 'o-queso'], cantidad: 1 }]);
    expect(JSON.parse(sessionStorage.getItem('carrito:rest:centro') ?? '').lineas[0].opcionIds).toEqual([
      'o-queso',
      'o-roja',
    ]);
    expect(leerCarrito('rest', 'centro')[0]?.opcionIds).toEqual(['o-queso', 'o-roja']);
  });

  it('012/RF-14: JSON roto o cantidades fuera de rango se ignoran', () => {
    sessionStorage.setItem('carrito:rest:centro', '{roto');
    expect(leerCarrito('rest', 'centro')).toEqual([]);
    sessionStorage.setItem('carrito:rest:centro', '[1,2]');
    expect(leerCarrito('rest', 'centro')).toEqual([]);
    sessionStorage.setItem(
      'carrito:rest:centro',
      JSON.stringify({ a: 0, b: 150, c: 'x', d: 1.5, e: -1, f: null, g: 3, h: 99 }),
    );
    expect(leerCarrito('rest', 'centro')).toEqual([
      { varianteId: 'g', opcionIds: [], cantidad: 3 },
      { varianteId: 'h', opcionIds: [], cantidad: 99 },
    ]);
  });

  it('013/RF-11: líneas inválidas o repetidas del formato v2 se ignoran', () => {
    sessionStorage.setItem(
      'carrito:rest:centro',
      JSON.stringify({
        v: 2,
        lineas: [
          { varianteId: 'v1', opcionIds: [], cantidad: 1 },
          { varianteId: 'v1', opcionIds: [], cantidad: 5 },
          { varianteId: '', opcionIds: [], cantidad: 1 },
          { varianteId: 'v2', opcionIds: [3], cantidad: 1 },
          { varianteId: 'v2', opcionIds: 'x', cantidad: 1 },
          { varianteId: 'v2', opcionIds: [], cantidad: 100 },
          null,
          { varianteId: 'v4', opcionIds: ['b', 'a'], cantidad: 2 },
        ],
      }),
    );
    expect(leerCarrito('rest', 'centro')).toEqual([
      { varianteId: 'v1', opcionIds: [], cantidad: 1 },
      { varianteId: 'v4', opcionIds: ['a', 'b'], cantidad: 2 },
    ]);
    sessionStorage.setItem('carrito:rest:centro', JSON.stringify({ v: 2, lineas: 'x' }));
    expect(leerCarrito('rest', 'centro')).toEqual([]);
  });

  it('012/RF-14: un sessionStorage que lanza da un carrito vacío sin error', () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('bloqueado');
    });
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('bloqueado');
    });
    expect(leerCarrito('rest', 'centro')).toEqual([]);
    expect(() => guardarCarrito('rest', 'centro', [{ varianteId: 'v1', opcionIds: [], cantidad: 1 }])).not.toThrow();
  });

  it('012/RF-14: guardar un carrito vacío quita la clave', () => {
    guardarCarrito('rest', 'centro', [{ varianteId: 'v1', opcionIds: [], cantidad: 1 }]);
    guardarCarrito('rest', 'centro', []);
    expect(sessionStorage.getItem('carrito:rest:centro')).toBeNull();
  });

  it('013/RF-10: la misma configuración suma con tope 99 y otra crea otra línea', () => {
    expect(claveLinea('v-gde', ['o-queso', 'o-roja'])).toBe('v-gde|o-queso,o-roja');
    const a = agregarLinea([], { varianteId: 'v-gde', opcionIds: ['o-roja'], cantidad: 60 });
    expect(a).toEqual({ lineas: [{ varianteId: 'v-gde', opcionIds: ['o-roja'], cantidad: 60 }], recortada: false });
    const b = agregarLinea(a.lineas, { varianteId: 'v-gde', opcionIds: ['o-roja'], cantidad: 50 });
    expect(b.lineas).toEqual([{ varianteId: 'v-gde', opcionIds: ['o-roja'], cantidad: 99 }]);
    expect(b.recortada).toBe(true);
    const c = agregarLinea(b.lineas, { varianteId: 'v-gde', opcionIds: ['o-queso', 'o-roja'], cantidad: 1 });
    expect(c.lineas).toHaveLength(2);
    expect(c.recortada).toBe(false);
    // El orden en que se eligieron las opciones no crea otra línea.
    const d = agregarLinea(c.lineas, { varianteId: 'v-gde', opcionIds: ['o-roja', 'o-queso'], cantidad: 1 });
    expect(d.lineas).toHaveLength(2);
    expect(d.lineas[1]?.cantidad).toBe(2);
    expect(quitarLinea(d.lineas, 'v-gde|o-roja')).toEqual([
      { varianteId: 'v-gde', opcionIds: ['o-queso', 'o-roja'], cantidad: 2 },
    ]);
  });

  it('013/RF-12: total y artículos con extras', () => {
    const { lineas } = conciliar(
      [
        { varianteId: 'v-gde', opcionIds: ['o-queso', 'o-roja'], cantidad: 2 },
        { varianteId: 'v1', opcionIds: [], cantidad: 1 },
      ],
      menu,
    );
    const pozole = lineas.find((l) => l.platilloId === 'p2');
    expect(pozole?.precioUnitarioCentavos).toBe(11000);
    expect(pozole?.configuracion).toBe('Grande · Salsa: Roja · Extras: Queso');
    expect(totalEnCentavos(lineas)).toBe(11000 * 2 + 5000);
    expect(contarArticulos(lineas)).toBe(3);
    expect(cantidadDePlatillo(lineas, 'p2')).toBe(2);
    expect(cantidadDePlatillo(lineas, 'p1')).toBe(1);
    expect(cantidadDePlatillo(lineas, 'p3')).toBe(0);
  });

  it('012/RF-15: conciliar quita lo que ya no está a la venta y toma nombre y precio del menú', () => {
    const { lineas, quitadas } = conciliar(
      [
        { varianteId: 'v3', opcionIds: [], cantidad: 2 },
        { varianteId: 'v1', opcionIds: [], cantidad: 1 },
        { varianteId: 'vAgotada', opcionIds: [], cantidad: 4 },
      ],
      menu,
    );
    expect(lineas.map((l) => [l.varianteId, l.nombre, l.precioUnitarioCentavos, l.cantidad])).toEqual([
      ['v1', 'Tacos', 5000, 1],
      ['v3', 'Agua', 2550, 2],
    ]);
    expect(quitadas).toBe(1);
    expect(conciliar([], menu)).toEqual({ lineas: [], quitadas: 0 });
  });

  it('013/RF-13: conciliar quita variante no ofrecida, opción ajena y selección fuera de regla', () => {
    const { lineas, quitadas } = conciliar(
      [
        { varianteId: 'v-ch', opcionIds: ['o-verde'], cantidad: 1 }, // válida
        { varianteId: 'v-ch', opcionIds: ['o-roja', 'o-queso'], cantidad: 1 }, // Extras no aplica a Chico
        { varianteId: 'v-gde', opcionIds: [], cantidad: 1 }, // falta la salsa obligatoria
        { varianteId: 'v-gde', opcionIds: ['o-roja', 'o-verde'], cantidad: 1 }, // sobra una salsa
        { varianteId: 'v-gde', opcionIds: ['o-roja', 'o-desactivada'], cantidad: 1 }, // opción que ya no existe
        { varianteId: 'v-otra', opcionIds: ['o-roja'], cantidad: 1 }, // variante no ofrecida
        { varianteId: 'v1', opcionIds: ['o-roja'], cantidad: 1 }, // un simple no lleva opciones
        { varianteId: 'v-ch', opcionIds: ['o-roja', 'o-roja'], cantidad: 1 }, // opción repetida
      ],
      menu,
    );
    expect(lineas.map((l) => l.clave)).toEqual(['v-ch|o-verde']);
    expect(quitadas).toBe(7);
  });

  it('015/RF-15: aplicarCambios quita las líneas quitadas', () => {
    const carrito = [
      { varianteId: 'v1', opcionIds: [], cantidad: 1 },
      { varianteId: 'v-ch', opcionIds: ['o-verde'], cantidad: 2 },
      { varianteId: 'v-ch', opcionIds: ['o-roja'], cantidad: 3 },
    ];
    const { lineas: enviadas } = conciliar(carrito, menu);
    expect(enviadas).toHaveLength(3);

    const resultado = aplicarCambios(carrito, enviadas, [
      { indice: 1, tipo: 'quitada' },
      { indice: 2, tipo: 'precio', precioAnterior: 80, precioNuevo: 85 }, // un cambio de precio no quita nada
      { indice: 9, tipo: 'quitada' }, // índice fuera de rango: se ignora
    ]);

    expect(resultado).toEqual([carrito[0], carrito[2]]);
    expect(aplicarCambios(carrito, enviadas, [])).toEqual(carrito);
  });
});
