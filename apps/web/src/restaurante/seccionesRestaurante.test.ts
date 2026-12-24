import { describe, expect, it } from 'vitest';
import type { Rol } from '../api/auth';
import { SECCION_INICIO, rutaRelativa, seccionActual, seccionesVisibles } from './seccionesRestaurante';

const nombres = (rol: Rol) => seccionesVisibles(rol).map((s) => s.nombre);

describe('secciones del portal', () => {
  it('032/RF-03: administrador_general ve las 8 secciones en orden', () => {
    expect(nombres('administrador_general')).toEqual([
      'Sucursales',
      'Menú',
      'Modificadores',
      'Agotados',
      'Cocina',
      'Caja',
      'Impresoras',
      'Usuarios',
    ]);
  });

  it('032/RF-03: administrador_sucursal ve Agotados, Cocina, Caja, Impresoras y Usuarios', () => {
    expect(nombres('administrador_sucursal')).toEqual(['Agotados', 'Cocina', 'Caja', 'Impresoras', 'Usuarios']);
  });

  it('032/RF-03: cajero ve Agotados y Caja', () => {
    expect(nombres('cajero')).toEqual(['Agotados', 'Caja']);
  });

  it('032/RF-03: cocinero ve Agotados y Cocina', () => {
    expect(nombres('cocinero')).toEqual(['Agotados', 'Cocina']);
  });

  it('032/RF-02: cada sección apunta a su ruta', () => {
    const rutas = [SECCION_INICIO, ...seccionesVisibles('administrador_general')].map(({ nombre, ruta }) => ({
      nombre,
      ruta,
    }));

    expect(rutas).toEqual([
      { nombre: 'Inicio', ruta: 'inicio' },
      { nombre: 'Sucursales', ruta: 'sucursales' },
      { nombre: 'Menú', ruta: 'menu/categorias' },
      { nombre: 'Modificadores', ruta: 'menu/modificadores' },
      { nombre: 'Agotados', ruta: 'disponibilidad' },
      { nombre: 'Cocina', ruta: 'tablero/cocina' },
      { nombre: 'Caja', ruta: 'tablero/caja' },
      { nombre: 'Impresoras', ruta: 'impresoras' },
      { nombre: 'Usuarios', ruta: 'usuarios' },
    ]);
  });

  it.each([
    ['inicio', 'Inicio'],
    ['sucursales', 'Sucursales'],
    ['sucursales/centro', 'Sucursales'],
    ['menu/categorias', 'Menú'],
    ['menu/categorias/abc/platillos', 'Menú'],
    ['menu/platillos/abc/variantes', 'Menú'],
    ['menu/platillos/abc/modificadores', 'Menú'],
    ['menu/modificadores', 'Modificadores'],
    ['menu/modificadores/abc/opciones', 'Modificadores'],
    ['disponibilidad', 'Agotados'],
    ['tablero/cocina', 'Cocina'],
    ['tablero/caja', 'Caja'],
    ['impresoras', 'Impresoras'],
    ['usuarios', 'Usuarios'],
  ])('032/RF-04: seccionActual marca la sección de cada ruta (%s → %s)', (ruta, nombre) => {
    expect(seccionActual(ruta)).toBe(nombre);
    expect(seccionActual(`${ruta}/`)).toBe(nombre);
  });

  it.each(['elegir-sucursal', 'login', 'xyz', '', 'menu', 'usuarios-antiguos'])(
    '032/RF-04: elegir-sucursal y rutas desconocidas no marcan ninguna (%s)',
    (ruta) => {
      expect(seccionActual(ruta)).toBeNull();
    },
  );

  it('032/RF-04: seccionActual no distingue mayúsculas en la ruta', () => {
    expect(seccionActual('Usuarios')).toBe('Usuarios');
    expect(seccionActual('Menu/Platillos/abc/Variantes')).toBe('Menú');
    expect(seccionActual('INICIO')).toBe('Inicio');
    expect(seccionActual(rutaRelativa('/r/La-Esquina/Usuarios/'))).toBe('Usuarios');
  });

  it.each([
    ['/r/La-Esquina/usuarios/', 'usuarios'],
    ['/R/la-esquina/menu/modificadores', 'menu/modificadores'],
    ['/r/la-esquina', ''],
    ['/r/la-esquina/', ''],
  ])('032/RF-04: rutaRelativa quita el slug sin importar mayúsculas y la barra final (%s)', (pathname, esperada) => {
    expect(rutaRelativa(pathname)).toBe(esperada);
  });
});
