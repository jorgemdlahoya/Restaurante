import { pedirApi } from '../api/cliente';
import { json } from './api';

export type Variante = {
  id: string;
  platilloId: string;
  nombre: string;
  precio: number;
  sku: string | null;
  activa: boolean;
};
export type DatosVariante = { nombre: string; precio: number; sku: string | null };

const raiz = (slugRestaurante: string) => `/api/r/${encodeURIComponent(slugRestaurante)}`;

/** Clave de consulta de las variantes de un platillo. */
export const claveVariantes = (slugRestaurante: string, platilloId: string) => [
  'variantes',
  slugRestaurante,
  platilloId,
];

export function listarVariantes(token: string, slugRestaurante: string, platilloId: string): Promise<Variante[]> {
  return pedirApi<Variante[]>(`${raiz(slugRestaurante)}/platillos/${encodeURIComponent(platilloId)}/variantes`, { token });
}

export function crearVariante(
  token: string,
  slugRestaurante: string,
  platilloId: string,
  datos: DatosVariante,
): Promise<Variante> {
  return pedirApi<Variante>(
    `${raiz(slugRestaurante)}/platillos/${encodeURIComponent(platilloId)}/variantes`,
    json('POST', datos, token),
  );
}

export function editarVariante(token: string, slugRestaurante: string, id: string, datos: DatosVariante): Promise<Variante> {
  return pedirApi<Variante>(`${raiz(slugRestaurante)}/variantes/${encodeURIComponent(id)}`, json('PUT', datos, token));
}

export function cambiarEstadoVariante(
  token: string,
  slugRestaurante: string,
  id: string,
  activa: boolean,
): Promise<Variante> {
  return pedirApi<Variante>(`${raiz(slugRestaurante)}/variantes/${encodeURIComponent(id)}/estado`, json('PUT', { activa }, token));
}

export function eliminarVariante(token: string, slugRestaurante: string, id: string): Promise<void> {
  return pedirApi<void>(`${raiz(slugRestaurante)}/variantes/${encodeURIComponent(id)}`, { method: 'DELETE', token });
}
