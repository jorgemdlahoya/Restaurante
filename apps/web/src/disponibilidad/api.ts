import { pedirApi } from '../api/cliente';

// Disponibilidad por sucursal (feature 010): lo agotado del menú común en cada sucursal.

export type DisponibilidadVariante = { id: string; nombre: string; agotada: boolean };
export type DisponibilidadPlatillo = {
  id: string;
  nombre: string;
  agotado: boolean;
  variantes: DisponibilidadVariante[];
};
export type DisponibilidadCategoria = { id: string; nombre: string; platillos: DisponibilidadPlatillo[] };
export type Disponibilidad = { categorias: DisponibilidadCategoria[] };

export const raizDisponibilidad = (slugRestaurante: string, slugSucursal: string) =>
  `/api/r/${encodeURIComponent(slugRestaurante)}/s/${encodeURIComponent(slugSucursal)}/disponibilidad`;

/** Clave de consulta de la disponibilidad de una sucursal. */
export const claveDisponibilidad = (slugRestaurante: string, slugSucursal: string) => [
  'disponibilidad',
  slugRestaurante,
  slugSucursal,
];

export function obtenerDisponibilidad(token: string, slugRestaurante: string, slugSucursal: string): Promise<Disponibilidad> {
  return pedirApi<Disponibilidad>(raizDisponibilidad(slugRestaurante, slugSucursal), { token });
}
