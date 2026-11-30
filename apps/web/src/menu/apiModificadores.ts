import { pedirApi } from '../api/cliente';
import { json } from './api';

export type GrupoModificadores = {
  id: string;
  nombre: string;
  minimo: number;
  maximo: number;
  esObligatorio: boolean;
  activo: boolean;
  platillosQueLoUsan: number;
  /** 011/RF-13: opciones activas no eliminadas y si el grupo se puede ofrecer (011/RF-12). */
  opcionesActivas: number;
  completo: boolean;
};
export type DatosGrupo = { nombre: string; minimo: number; maximo: number };

const raiz = (slugRestaurante: string) => `/api/r/${encodeURIComponent(slugRestaurante)}/grupos-modificadores`;

/** Clave de consulta del catálogo de grupos. */
export const claveGrupos = (slugRestaurante: string) => ['grupos-modificadores', slugRestaurante];

export function listarGrupos(token: string, slugRestaurante: string): Promise<GrupoModificadores[]> {
  return pedirApi<GrupoModificadores[]>(raiz(slugRestaurante), { token });
}

export function crearGrupo(token: string, slugRestaurante: string, datos: DatosGrupo): Promise<GrupoModificadores> {
  return pedirApi<GrupoModificadores>(raiz(slugRestaurante), json('POST', datos, token));
}

export function editarGrupo(
  token: string,
  slugRestaurante: string,
  id: string,
  datos: DatosGrupo,
): Promise<GrupoModificadores> {
  return pedirApi<GrupoModificadores>(`${raiz(slugRestaurante)}/${encodeURIComponent(id)}`, json('PUT', datos, token));
}

export function cambiarEstadoGrupo(
  token: string,
  slugRestaurante: string,
  id: string,
  activo: boolean,
): Promise<GrupoModificadores> {
  return pedirApi<GrupoModificadores>(
    `${raiz(slugRestaurante)}/${encodeURIComponent(id)}/estado`,
    json('PUT', { activo }, token),
  );
}

export type GruposDeVariante = { varianteId: string; nombre: string; grupos: GrupoModificadores[] };
export type GruposDePlatillo = { platillo: GrupoModificadores[]; variantes: GruposDeVariante[] };

const raizMenu = (slugRestaurante: string) => `/api/r/${encodeURIComponent(slugRestaurante)}`;
const deDestino = (slugRestaurante: string, tipo: 'platillos' | 'variantes', id: string) =>
  `${raizMenu(slugRestaurante)}/${tipo}/${encodeURIComponent(id)}/grupos-modificadores`;

/** Clave de consulta de los grupos de un platillo y sus variantes. */
export const claveGruposDePlatillo = (slugRestaurante: string, platilloId: string) => [
  'grupos-de-platillo',
  slugRestaurante,
  platilloId,
];

export function obtenerGruposDePlatillo(token: string, slugRestaurante: string, platilloId: string): Promise<GruposDePlatillo> {
  return pedirApi<GruposDePlatillo>(deDestino(slugRestaurante, 'platillos', platilloId), { token });
}

export function vincularAPlatillo(token: string, slugRestaurante: string, platilloId: string, grupoId: string): Promise<void> {
  return pedirApi<void>(deDestino(slugRestaurante, 'platillos', platilloId), json('POST', { grupoId }, token));
}

export function vincularAVariante(token: string, slugRestaurante: string, varianteId: string, grupoId: string): Promise<void> {
  return pedirApi<void>(deDestino(slugRestaurante, 'variantes', varianteId), json('POST', { grupoId }, token));
}

export function desvincularDePlatillo(
  token: string,
  slugRestaurante: string,
  platilloId: string,
  grupoId: string,
): Promise<void> {
  return pedirApi<void>(`${deDestino(slugRestaurante, 'platillos', platilloId)}/${encodeURIComponent(grupoId)}`, {
    method: 'DELETE',
    token,
  });
}

export function desvincularDeVariante(
  token: string,
  slugRestaurante: string,
  varianteId: string,
  grupoId: string,
): Promise<void> {
  return pedirApi<void>(`${deDestino(slugRestaurante, 'variantes', varianteId)}/${encodeURIComponent(grupoId)}`, {
    method: 'DELETE',
    token,
  });
}

export function eliminarGrupo(token: string, slugRestaurante: string, id: string): Promise<void> {
  return pedirApi<void>(`${raiz(slugRestaurante)}/${encodeURIComponent(id)}`, { method: 'DELETE', token });
}
