import type { Page, Route } from '@playwright/test';

// Ayudas de la suite simulada para la disponibilidad por sucursal (feature 010).

export type VarianteDisponibilidadSimulada = { id: string; nombre: string; agotada: boolean };
export type PlatilloDisponibilidadSimulado = {
  id: string;
  nombre: string;
  agotado: boolean;
  variantes: VarianteDisponibilidadSimulada[];
};
export type CategoriaDisponibilidadSimulada = { id: string; nombre: string; platillos: PlatilloDisponibilidadSimulado[] };
export type DisponibilidadSimulada = { categorias: CategoriaDisponibilidadSimulada[] };

function json(route: Route, status: number, cuerpo: unknown) {
  return route.fulfill({ status, contentType: 'application/json', body: JSON.stringify(cuerpo) });
}

/**
 * Simula `GET /api/r/{slug}/s/{sucursal}/disponibilidad` con estado por sucursal. Una sucursal que no está en
 * `porSucursal` responde 404 "Sucursal no disponible", como el middleware del servidor. Registra las consultas.
 */
export async function simularDisponibilidad(
  page: Page,
  slugRestaurante: string,
  porSucursal: Record<string, DisponibilidadSimulada>,
) {
  const estado: Record<string, DisponibilidadSimulada> = structuredClone(porSucursal);
  const consultas: string[] = [];

  await page.route(new RegExp(`/api/r/${slugRestaurante}/s/([^/]+)/disponibilidad$`), (route) => {
    const sucursal = new URL(route.request().url()).pathname.split('/').at(-2)!;
    consultas.push(sucursal);
    const datos = estado[sucursal];
    if (!datos) {
      return route.fulfill({
        status: 404,
        contentType: 'application/problem+json',
        body: JSON.stringify({
          status: 404,
          title: 'Sucursal no disponible',
          detail: 'La dirección no corresponde a una sucursal de este restaurante.',
        }),
      });
    }
    return json(route, 200, datos);
  });

  return { estado, consultas };
}

export function platilloDisponible(
  parcial: Partial<PlatilloDisponibilidadSimulado> & Pick<PlatilloDisponibilidadSimulado, 'id' | 'nombre'>,
): PlatilloDisponibilidadSimulado {
  return { agotado: false, variantes: [{ id: `${parcial.id}-v`, nombre: 'Regular', agotada: false }], ...parcial };
}
