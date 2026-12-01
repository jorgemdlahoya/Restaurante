import { describe, expect, it } from 'vitest';
import type { GrupoPublico, PlatilloPublico } from './apiMenu';
import {
  alCambiarVariante,
  faltantes,
  gruposQueAplican,
  precioUnitarioCentavos,
  seleccionValida,
  textoConfiguracion,
  textoCostoExtra,
} from './seleccion';

type Configurable = Extract<PlatilloPublico, { tipo: 'configurable' }>;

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
    { id: 'o-aguacate', nombre: 'Aguacate', precioExtra: 15.5 },
  ],
};

const platillo: Configurable = {
  id: 'p1',
  nombre: 'Hamburguesa',
  descripcion: null,
  tipo: 'configurable',
  precioDesde: 100,
  ingredientes: ['Carne'],
  grupos: [salsa],
  variantes: [
    { id: 'v-grande', nombre: 'Grande', precio: 120, grupos: [extras] },
    { id: 'v-chico', nombre: 'Chico', precio: 100, grupos: [] },
  ],
};

describe('seleccion', () => {
  it('013/RF-07: al cambiar de variante se limpian sólo los grupos de la anterior', () => {
    const elegidas = ['o-roja', 'o-queso', 'o-tocino'];
    expect(gruposQueAplican(platillo, 'v-grande').map((g) => g.id)).toEqual(['g-salsa', 'g-extras']);
    expect(gruposQueAplican(platillo, 'v-chico').map((g) => g.id)).toEqual(['g-salsa']);
    expect(alCambiarVariante(platillo, elegidas, 'v-chico')).toEqual(['o-roja']);
    expect(alCambiarVariante(platillo, elegidas, 'v-grande')).toEqual(elegidas);
  });

  it('013/RF-08: precio unitario en centavos con extras', () => {
    expect(precioUnitarioCentavos(platillo, 'v-grande', ['o-roja', 'o-queso', 'o-tocino'])).toBe(13000);
    const centavos: Configurable = {
      ...platillo,
      variantes: [{ id: 'v1', nombre: 'Única', precio: 33.33, grupos: [] }],
      grupos: [{ ...salsa, opciones: [{ id: 'o1', nombre: 'Extra', precioExtra: 0.01 }] }],
    };
    expect(precioUnitarioCentavos(centavos, 'v1', ['o1'])).toBe(3334);
  });

  it('013/RF-12: el precio unitario con extras permite totalizar líneas (unitario × cantidad)', () => {
    const lineas = [
      { varianteId: 'v-grande', opcionIds: ['o-roja', 'o-queso'], cantidad: 2 },
      { varianteId: 'v-chico', opcionIds: ['o-verde'], cantidad: 3 },
    ];
    const total = lineas.reduce(
      (suma, l) => suma + precioUnitarioCentavos(platillo, l.varianteId, l.opcionIds) * l.cantidad,
      0,
    );
    expect(total).toBe(13000 * 2 + 10000 * 3);
  });

  it('013/RF-09: la selección valida mínimos, máximos y opciones ajenas', () => {
    expect(seleccionValida(platillo, 'v-grande', ['o-roja'])).toBe(true);
    expect(seleccionValida(platillo, 'v-grande', [])).toBe(false); // falta salsa
    expect(seleccionValida(platillo, 'v-grande', ['o-roja', 'o-verde'])).toBe(false); // sobra
    expect(seleccionValida(platillo, 'v-grande', ['o-roja', 'o-queso', 'o-tocino', 'o-aguacate'])).toBe(false);
    expect(seleccionValida(platillo, 'v-chico', ['o-roja', 'o-queso'])).toBe(false); // ajena a Chico
    expect(seleccionValida(platillo, 'v-chico', ['o-roja', 'o-fantasma'])).toBe(false);
    expect(faltantes(salsa, [])).toBe(1);
    expect(faltantes(salsa, ['o-roja'])).toBe(0);
    expect(faltantes(extras, [])).toBe(0);
    expect(faltantes({ ...extras, minimo: 2 }, ['o-queso', 'o-roja'])).toBe(1);
  });

  it('013/RF-14: texto de configuración', () => {
    expect(textoConfiguracion(platillo, 'v-grande', ['o-roja', 'o-queso', 'o-tocino'])).toBe(
      'Grande · Salsa: Roja · Extras: Queso, Tocino',
    );
    expect(textoConfiguracion(platillo, 'v-chico', ['o-verde'])).toBe('Chico · Salsa: Verde');
    const unaVariante: Configurable = { ...platillo, variantes: [platillo.variantes[1]] };
    expect(textoConfiguracion(unaVariante, 'v-chico', ['o-verde'])).toBe('Salsa: Verde');
    expect(textoConfiguracion(unaVariante, 'v-chico', [])).toBe('');
  });

  it('013/RF-06: costo extra +$10.00 y nada para 0', () => {
    expect(textoCostoExtra(10)).toBe('+$10.00');
    expect(textoCostoExtra(0)).toBe('');
  });
});
