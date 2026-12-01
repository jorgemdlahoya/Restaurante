import { pedirApi } from '../api/cliente';

export type PlatilloPublico = { id: string; nombre: string; descripcion: string | null } & (
  | { tipo: 'simple'; varianteId: string; precio: number }
  | { tipo: 'configurable'; precioDesde: number }
);

export type MenuPublico = {
  categorias: { id: string; nombre: string; platillos: PlatilloPublico[] }[];
};

export function claveMenu(slug: string, sucursal: string) {
  return ['menu-publico', slug, sucursal] as const;
}

// Endpoint anónimo: nunca se envía token.
export function obtenerMenu(slug: string, sucursal: string): Promise<MenuPublico> {
  return pedirApi<MenuPublico>(
    `/api/r/${encodeURIComponent(slug)}/s/${encodeURIComponent(sucursal)}/menu`,
  );
}
