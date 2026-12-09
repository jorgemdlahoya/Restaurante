import { pedirApi } from '../api/cliente';

export type SucursalDirectorio = {
  nombre: string;
  slug: string;
  direccion: string;
  whatsApp: string;
  abierta: boolean;
  estado: string;
  /** 015/RF-17: abierta o dentro de los 30 minutos posteriores al cierre; el servidor lo calcula. */
  aceptaPedidos: boolean;
};

export function claveDirectorio(slug: string) {
  return ['directorio', slug] as const;
}

// Endpoint anónimo: nunca se envía token.
export function obtenerDirectorio(slug: string): Promise<SucursalDirectorio[]> {
  return pedirApi<SucursalDirectorio[]>(`/api/r/${encodeURIComponent(slug)}/directorio`);
}
