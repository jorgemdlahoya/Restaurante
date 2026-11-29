import type { Page, Route } from '@playwright/test';
import type { PlatilloSimulado } from './apiSimuladaPlatillos';

// Ayudas de la suite simulada para las variantes de los platillos (feature 007).

export type VarianteSimulada = {
  id: string;
  platilloId: string;
  nombre: string;
  precio: number;
  sku: string | null;
  activa: boolean;
};

type OpcionesVariantes = {
  /** Si es `true`, DELETE de la única variante de un platillo responde 409 como el servidor. */
  eliminarUnica?: boolean;
};

function json(route: Route, status: number, cuerpo: unknown) {
  return route.fulfill({ status, contentType: 'application/json', body: JSON.stringify(cuerpo) });
}

function noEncontrado(route: Route, detail: string) {
  return json(route, 404, { status: 404, title: 'No encontrado', detail });
}

function ordenadas(variantes: VarianteSimulada[]) {
  return [...variantes].sort((a, b) => a.precio - b.precio || a.nombre.localeCompare(b.nombre));
}

/**
 * Simula los endpoints de variantes con estado en memoria: GET y POST `/platillos/{id}/variantes`
 * (ordenadas por precio y nombre), PUT `/variantes/{id}`, PUT `/variantes/{id}/estado` y DELETE
 * `/variantes/{id}`. `platillos` es la lista viva de `simularPlatillos` (registrar después de ella).
 */
export async function simularVariantes(
  page: Page,
  slugRestaurante: string,
  platillos: PlatilloSimulado[],
  iniciales: VarianteSimulada[],
  opciones: OpcionesVariantes = {},
) {
  const variantes = iniciales.map((v) => ({ ...v }));
  const altas: { platilloId: string; cuerpo: Record<string, unknown> }[] = [];
  const ediciones: { id: string; cuerpo: Record<string, unknown> }[] = [];
  const cambiosDeEstado: { id: string; cuerpo: unknown }[] = [];
  const eliminaciones: string[] = [];
  const base = `/api/r/${slugRestaurante}`;

  await page.route(new RegExp(`${base}/platillos/[^/]+/variantes$`), (route) => {
    const platilloId = new URL(route.request().url()).pathname.split('/').at(-2)!;
    if (!platillos.some((p) => p.id === platilloId)) return noEncontrado(route, 'Platillo no encontrado');

    if (route.request().method() === 'GET') {
      return json(route, 200, ordenadas(variantes.filter((v) => v.platilloId === platilloId)));
    }
    const cuerpo = route.request().postDataJSON() as Record<string, unknown>;
    altas.push({ platilloId, cuerpo });
    const nueva: VarianteSimulada = {
      id: `var-nueva-${altas.length}`,
      platilloId,
      nombre: String(cuerpo.nombre).trim(),
      precio: Number(cuerpo.precio),
      sku: (cuerpo.sku as string | null) ?? null,
      activa: true,
    };
    variantes.push(nueva);
    return json(route, 201, nueva);
  });

  await page.route(new RegExp(`${base}/variantes/[^/?]+$`), (route) => {
    const metodo = route.request().method();
    const id = new URL(route.request().url()).pathname.split('/').at(-1)!;
    const indice = variantes.findIndex((v) => v.id === id);
    if (metodo === 'DELETE') {
      eliminaciones.push(id);
      if (indice < 0) return noEncontrado(route, 'Variante no encontrada');
      const delPlatillo = variantes.filter((v) => v.platilloId === variantes[indice].platilloId);
      if (opciones.eliminarUnica && delPlatillo.length === 1) {
        return route.fulfill({
          status: 409,
          contentType: 'application/problem+json',
          body: JSON.stringify({
            status: 409,
            title: 'Conflicto',
            detail: 'No se puede eliminar la única variante del platillo',
          }),
        });
      }
      variantes.splice(indice, 1);
      return route.fulfill({ status: 204 });
    }
    if (metodo !== 'PUT') return route.fallback();
    const cuerpo = route.request().postDataJSON() as Record<string, unknown>;
    ediciones.push({ id, cuerpo });
    if (indice < 0) return noEncontrado(route, 'Variante no encontrada');
    Object.assign(variantes[indice], {
      nombre: String(cuerpo.nombre).trim(),
      precio: Number(cuerpo.precio),
      sku: (cuerpo.sku as string | null) ?? null,
    });
    return json(route, 200, variantes[indice]);
  });

  await page.route(new RegExp(`${base}/variantes/[^/]+/estado$`), (route) => {
    const id = new URL(route.request().url()).pathname.split('/').at(-2)!;
    const cuerpo = route.request().postDataJSON() as { activa: boolean };
    cambiosDeEstado.push({ id, cuerpo });
    const variante = variantes.find((v) => v.id === id);
    if (!variante) return noEncontrado(route, 'Variante no encontrada');
    variante.activa = cuerpo.activa;
    return json(route, 200, variante);
  });

  return { variantes, altas, ediciones, cambiosDeEstado, eliminaciones };
}

export function variante(
  parcial: Partial<VarianteSimulada> & Pick<VarianteSimulada, 'id' | 'nombre' | 'platilloId'>,
): VarianteSimulada {
  return { precio: 10, sku: null, activa: true, ...parcial };
}
