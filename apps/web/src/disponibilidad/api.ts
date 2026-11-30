import { pedirApi } from '../api/cliente';
import { json } from '../menu/api';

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

export function cambiarDisponibilidadPlatillo(
  token: string,
  slugRestaurante: string,
  slugSucursal: string,
  platilloId: string,
  agotado: boolean,
): Promise<DisponibilidadPlatillo> {
  return pedirApi<DisponibilidadPlatillo>(
    `${raizDisponibilidad(slugRestaurante, slugSucursal)}/platillos/${encodeURIComponent(platilloId)}`,
    json('PUT', { agotado }, token),
  );
}

export function cambiarDisponibilidadVariante(
  token: string,
  slugRestaurante: string,
  slugSucursal: string,
  varianteId: string,
  agotada: boolean,
): Promise<{ id: string; agotada: boolean }> {
  return pedirApi<{ id: string; agotada: boolean }>(
    `${raizDisponibilidad(slugRestaurante, slugSucursal)}/variantes/${encodeURIComponent(varianteId)}`,
    json('PUT', { agotada }, token),
  );
}

/** Copia de la disponibilidad con un platillo reemplazado (respuesta del PUT de platillo). */
export function conPlatillo(d: Disponibilidad, platillo: DisponibilidadPlatillo): Disponibilidad {
  return {
    categorias: d.categorias.map((c) => ({
      ...c,
      platillos: c.platillos.map((p) => (p.id === platillo.id ? platillo : p)),
    })),
  };
}

/** Copia de la disponibilidad con el estado de una variante cambiado (respuesta del PUT de variante). */
export function conVariante(d: Disponibilidad, varianteId: string, agotada: boolean): Disponibilidad {
  return {
    categorias: d.categorias.map((c) => ({
      ...c,
      platillos: c.platillos.map((p) => ({
        ...p,
        variantes: p.variantes.map((v) => (v.id === varianteId ? { ...v, agotada } : v)),
      })),
    })),
  };
}
