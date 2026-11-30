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
type OpcionesDisponibilidad = {
  /** Si se indica, todo PUT responde con este estado de error (p. ej. 403). */
  errorAlCambiar?: number;
};

export async function simularDisponibilidad(
  page: Page,
  slugRestaurante: string,
  porSucursal: Record<string, DisponibilidadSimulada>,
  opciones: OpcionesDisponibilidad = {},
) {
  const estado: Record<string, DisponibilidadSimulada> = structuredClone(porSucursal);
  const consultas: string[] = [];
  const cambios: { sucursal: string; destino: string; cuerpo: unknown }[] = [];

  // PUT …/disponibilidad/platillos/{id} y …/variantes/{id} (010/RF-02, RF-03), con estado.
  await page.route(
    new RegExp(`/api/r/${slugRestaurante}/s/([^/]+)/disponibilidad/(platillos|variantes)/([^/]+)$`),
    (route) => {
      const partes = new URL(route.request().url()).pathname.split('/');
      const [sucursal, tipo, id] = [partes.at(-4)!, partes.at(-2)!, partes.at(-1)!];
      const cuerpo = route.request().postDataJSON() as { agotado?: boolean; agotada?: boolean };
      cambios.push({ sucursal, destino: `${tipo}/${id}`, cuerpo });
      if (opciones.errorAlCambiar) {
        const titulo = opciones.errorAlCambiar === 403 ? 'Acceso denegado' : 'Error';
        return route.fulfill({
          status: opciones.errorAlCambiar,
          contentType: 'application/problem+json',
          body: JSON.stringify({ status: opciones.errorAlCambiar, title: titulo }),
        });
      }
      const platillos = (estado[sucursal]?.categorias ?? []).flatMap((c) => c.platillos);
      if (tipo === 'platillos') {
        const platillo = platillos.find((p) => p.id === id);
        if (!platillo) return json(route, 404, { status: 404, title: 'No encontrado', detail: 'Platillo no encontrado' });
        platillo.agotado = Boolean(cuerpo.agotado);
        return json(route, 200, platillo);
      }
      const variante = platillos.flatMap((p) => p.variantes).find((v) => v.id === id);
      if (!variante) return json(route, 404, { status: 404, title: 'No encontrado', detail: 'Variante no encontrada' });
      variante.agotada = Boolean(cuerpo.agotada);
      return json(route, 200, { id: variante.id, agotada: variante.agotada });
    },
  );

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

  return { estado, consultas, cambios };
}

export function platilloDisponible(
  parcial: Partial<PlatilloDisponibilidadSimulado> & Pick<PlatilloDisponibilidadSimulado, 'id' | 'nombre'>,
): PlatilloDisponibilidadSimulado {
  return { agotado: false, variantes: [{ id: `${parcial.id}-v`, nombre: 'Regular', agotada: false }], ...parcial };
}
