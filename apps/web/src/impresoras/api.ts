import { pedirApi } from '../api/cliente';
import { json } from '../menu/api';

// Impresoras de cada sucursal (feature 021): teléfonos Android con impresora Bluetooth.

export type Estacion = 'Mostrador' | 'Cocina';
export const ESTACIONES: Estacion[] = ['Mostrador', 'Cocina'];
export type AnchoPapel = 58 | 80;

export type Impresora = { id: string; nombre: string; ancho: AnchoPapel; estaciones: Estacion[] };
export type ImpresoraConCodigo = Impresora & { codigoVinculacion: string };
export type DatosImpresora = { nombre: string; ancho: AnchoPapel; estaciones: Estacion[] };

const raizImpresoras = (slugRestaurante: string, slugSucursal: string) =>
  `/api/r/${encodeURIComponent(slugRestaurante)}/s/${encodeURIComponent(slugSucursal)}/impresoras`;

/** Clave de consulta de las impresoras de una sucursal. */
export const claveImpresoras = (slugRestaurante: string, slugSucursal: string) => [
  'impresoras',
  slugRestaurante,
  slugSucursal,
];

export function listarImpresoras(token: string, slugRestaurante: string, slugSucursal: string): Promise<Impresora[]> {
  return pedirApi<Impresora[]>(raizImpresoras(slugRestaurante, slugSucursal), { token });
}

export function crearImpresora(
  token: string,
  slugRestaurante: string,
  slugSucursal: string,
  datos: DatosImpresora,
): Promise<ImpresoraConCodigo> {
  return pedirApi<ImpresoraConCodigo>(raizImpresoras(slugRestaurante, slugSucursal), json('POST', datos, token));
}

export function editarImpresora(
  token: string,
  slugRestaurante: string,
  slugSucursal: string,
  id: string,
  datos: DatosImpresora,
): Promise<Impresora> {
  return pedirApi<Impresora>(
    `${raizImpresoras(slugRestaurante, slugSucursal)}/${encodeURIComponent(id)}`,
    json('PUT', datos, token),
  );
}

export function regenerarCodigo(
  token: string,
  slugRestaurante: string,
  slugSucursal: string,
  id: string,
): Promise<ImpresoraConCodigo> {
  return pedirApi<ImpresoraConCodigo>(`${raizImpresoras(slugRestaurante, slugSucursal)}/${encodeURIComponent(id)}/codigo`, {
    method: 'POST',
    token,
  });
}

export function darDeBajaImpresora(token: string, slugRestaurante: string, slugSucursal: string, id: string): Promise<void> {
  return pedirApi<void>(`${raizImpresoras(slugRestaurante, slugSucursal)}/${encodeURIComponent(id)}`, {
    method: 'DELETE',
    token,
  });
}

/** "Mostrador y Cocina", "Cocina"… en el orden fijo de las estaciones. */
export function textoEstaciones(estaciones: Estacion[]): string {
  return ESTACIONES.filter((e) => estaciones.includes(e)).join(' y ');
}
