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

export function eliminarGrupo(token: string, slugRestaurante: string, id: string): Promise<void> {
  return pedirApi<void>(`${raiz(slugRestaurante)}/${encodeURIComponent(id)}`, { method: 'DELETE', token });
}
