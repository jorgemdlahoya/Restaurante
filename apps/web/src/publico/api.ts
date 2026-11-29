import { pedirApi } from '../api/cliente';

export type SucursalDirectorio = {
  nombre: string;
  slug: string;
  direccion: string;
  whatsApp: string;
  abierta: boolean;
  estado: string;
};

export function claveDirectorio(slug: string) {
  return ['directorio', slug] as const;
}

// Endpoint anónimo: nunca se envía token.
export function obtenerDirectorio(slug: string): Promise<SucursalDirectorio[]> {
  return pedirApi<SucursalDirectorio[]>(`/api/r/${encodeURIComponent(slug)}/directorio`);
}
