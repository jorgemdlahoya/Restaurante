import { pedirApi } from '../api/cliente';
import { json } from './api';

// API de las opciones de los grupos de modificadores (feature 011).

export type Opcion = {
  id: string;
  grupoId: string;
  nombre: string;
  precioExtra: number;
  orden: number;
  activa: boolean;
};
export type DatosOpcion = { nombre: string; precioExtra: number; orden: number };

const raizMenu = (slugRestaurante: string) => `/api/r/${encodeURIComponent(slugRestaurante)}`;
const deGrupo = (slugRestaurante: string, grupoId: string) =>
  `${raizMenu(slugRestaurante)}/grupos-modificadores/${encodeURIComponent(grupoId)}/opciones`;
const deOpcion = (slugRestaurante: string, id: string) => `${raizMenu(slugRestaurante)}/opciones/${encodeURIComponent(id)}`;

/** Clave de consulta de las opciones de un grupo. */
export const claveOpciones = (slugRestaurante: string, grupoId: string) => ['opciones', slugRestaurante, grupoId];

export function listarOpciones(token: string, slugRestaurante: string, grupoId: string): Promise<Opcion[]> {
  return pedirApi<Opcion[]>(deGrupo(slugRestaurante, grupoId), { token });
}

export function crearOpcion(token: string, slugRestaurante: string, grupoId: string, datos: DatosOpcion): Promise<Opcion> {
  return pedirApi<Opcion>(deGrupo(slugRestaurante, grupoId), json('POST', datos, token));
}

export function editarOpcion(token: string, slugRestaurante: string, id: string, datos: DatosOpcion): Promise<Opcion> {
  return pedirApi<Opcion>(deOpcion(slugRestaurante, id), json('PUT', datos, token));
}

export function cambiarEstadoOpcion(token: string, slugRestaurante: string, id: string, activa: boolean): Promise<Opcion> {
  return pedirApi<Opcion>(`${deOpcion(slugRestaurante, id)}/estado`, json('PUT', { activa }, token));
}

export function eliminarOpcion(token: string, slugRestaurante: string, id: string): Promise<void> {
  return pedirApi<void>(deOpcion(slugRestaurante, id), { method: 'DELETE', token });
}
