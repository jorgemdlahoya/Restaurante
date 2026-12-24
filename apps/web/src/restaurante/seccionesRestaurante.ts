import type { Rol } from '../api/auth';
import { ROLES_IMPRESORAS } from '../impresoras/ImpresorasPagina';
import { ROLES_CAJA } from '../tablero/TableroCajaPagina';
import { ROLES_COCINA } from '../tablero/TableroCocinaPagina';
import { ROLES_GESTION_USUARIOS } from '../usuarios/UsuariosPagina';
import { ROLES_RESTAURANTE } from './InicioRestaurante';

export type SeccionRestaurante = { nombre: string; ruta: string };

type Entrada = SeccionRestaurante & {
  // Es una función porque las pantallas que exportan sus roles también dibujan el menú: leer la
  // constante al cargar el módulo fallaría por la importación circular.
  roles: () => Rol[];
  patrones: RegExp[];
};

export const SECCION_INICIO: SeccionRestaurante = { nombre: 'Inicio', ruta: 'inicio' };

const soloGeneral = (): Rol[] => ['administrador_general'];

// El orden de la lista es el orden en que se muestran las secciones.
const SECCIONES: Entrada[] = [
  { nombre: 'Sucursales', ruta: 'sucursales', roles: soloGeneral, patrones: [/^sucursales(\/[^/]+)?$/] },
  {
    nombre: 'Menú',
    ruta: 'menu/categorias',
    roles: soloGeneral,
    patrones: [
      /^menu\/categorias$/,
      /^menu\/categorias\/[^/]+\/platillos$/,
      /^menu\/platillos\/[^/]+\/(variantes|modificadores)$/,
    ],
  },
  {
    nombre: 'Modificadores',
    ruta: 'menu/modificadores',
    roles: soloGeneral,
    patrones: [/^menu\/modificadores$/, /^menu\/modificadores\/[^/]+\/opciones$/],
  },
  {
    nombre: 'Agotados',
    ruta: 'disponibilidad',
    roles: () => ROLES_RESTAURANTE,
    patrones: [/^disponibilidad$/],
  },
  { nombre: 'Cocina', ruta: 'tablero/cocina', roles: () => ROLES_COCINA, patrones: [/^tablero\/cocina$/] },
  { nombre: 'Caja', ruta: 'tablero/caja', roles: () => ROLES_CAJA, patrones: [/^tablero\/caja$/] },
  { nombre: 'Impresoras', ruta: 'impresoras', roles: () => ROLES_IMPRESORAS, patrones: [/^impresoras$/] },
  {
    nombre: 'Usuarios',
    ruta: 'usuarios',
    roles: () => ROLES_GESTION_USUARIOS,
    patrones: [/^usuarios$/],
  },
];

export function seccionesVisibles(rol: Rol): SeccionRestaurante[] {
  return SECCIONES.filter((s) => s.roles().includes(rol)).map(({ nombre, ruta }) => ({ nombre, ruta }));
}

export function seccionActual(rutaRelativa: string): string | null {
  // React Router empareja sin distinguir mayúsculas; la sección marcada tiene que coincidir.
  const ruta = rutaRelativa.replace(/\/+$/, '').toLowerCase();
  if (ruta === SECCION_INICIO.ruta) return SECCION_INICIO.nombre;
  return SECCIONES.find((s) => s.patrones.some((patron) => patron.test(ruta)))?.nombre ?? null;
}

export function rutaRelativa(pathname: string): string {
  return pathname.replace(/^\/r\/[^/]+\/?/i, '').replace(/\/+$/, '');
}
