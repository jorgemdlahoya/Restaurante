import type { Page, Route } from '@playwright/test';
import { estaCompleto, type GrupoSimulado } from './apiSimuladaModificadores';

// Ayudas de la suite simulada para las opciones de modificadores (feature 011).

export type OpcionSimulada = {
  id: string;
  grupoId: string;
  nombre: string;
  precioExtra: number;
  orden: number;
  activa: boolean;
};

function json(route: Route, status: number, cuerpo: unknown) {
  return route.fulfill({ status, contentType: 'application/json', body: JSON.stringify(cuerpo) });
}

function problema(route: Route, status: number, title: string, detail: string) {
  return route.fulfill({
    status,
    contentType: 'application/problem+json',
    body: JSON.stringify({ status, title, detail }),
  });
}

function conflictoNombre(route: Route) {
  return route.fulfill({
    status: 409,
    contentType: 'application/problem+json',
    body: JSON.stringify({
      status: 409,
      title: 'Conflicto',
      errors: { nombre: ['Ya existe una opción con ese nombre en este grupo'] },
    }),
  });
}

const normalizar = (nombre: unknown) => String(nombre).trim().toLowerCase();

/** 011/RF-04: por orden, después por nombre y por id. */
function ordenadas(opciones: OpcionSimulada[]) {
  return [...opciones].sort(
    (a, b) => a.orden - b.orden || a.nombre.localeCompare(b.nombre) || a.id.localeCompare(b.id),
  );
}

/**
 * Simula las opciones con estado en memoria: GET y POST `/grupos-modificadores/{grupoId}/opciones`, PUT
 * `/opciones/{id}`, PUT `/opciones/{id}/estado` y DELETE `/opciones/{id}`. Un grupo que no está en `grupos` da 404
 * "Grupo no encontrado"; un nombre repetido en el grupo da 409 en `nombre`. Tras cada cambio recalcula
 * `opcionesActivas` y `completo` del grupo (la misma lista que devuelve `simularGrupos`). Registra los cuerpos.
 */
export async function simularOpciones(
  page: Page,
  slugRestaurante: string,
  grupos: GrupoSimulado[],
  iniciales: OpcionSimulada[],
) {
  const opciones = iniciales.map((o) => ({ ...o }));
  const altas: { grupoId: string; cuerpo: Record<string, unknown> }[] = [];
  const ediciones: { id: string; cuerpo: Record<string, unknown> }[] = [];
  const cambiosDeEstado: { id: string; cuerpo: unknown }[] = [];
  const eliminaciones: string[] = [];
  const base = `/api/r/${slugRestaurante}`;

  function recalcular(grupoId: string) {
    const g = grupos.find((x) => x.id === grupoId);
    if (!g) return;
    g.opcionesActivas = opciones.filter((o) => o.grupoId === grupoId && o.activa).length;
    g.completo = estaCompleto(g);
  }

  const repetido = (grupoId: string, nombre: unknown, excluirId?: string) =>
    opciones.some((o) => o.grupoId === grupoId && o.id !== excluirId && normalizar(o.nombre) === normalizar(nombre));

  await page.route(new RegExp(`${base}/grupos-modificadores/[^/]+/opciones$`), (route) => {
    const grupoId = new URL(route.request().url()).pathname.split('/').at(-2)!;
    if (!grupos.some((g) => g.id === grupoId)) return problema(route, 404, 'No encontrado', 'Grupo no encontrado');
    if (route.request().method() === 'GET') {
      return json(route, 200, ordenadas(opciones.filter((o) => o.grupoId === grupoId)));
    }
    const cuerpo = route.request().postDataJSON() as Record<string, unknown>;
    altas.push({ grupoId, cuerpo });
    if (repetido(grupoId, cuerpo.nombre)) return conflictoNombre(route);
    const nueva: OpcionSimulada = {
      id: `opcion-nueva-${altas.length}`,
      grupoId,
      nombre: String(cuerpo.nombre).trim(),
      precioExtra: Number(cuerpo.precioExtra),
      orden: Number(cuerpo.orden),
      activa: true,
    };
    opciones.push(nueva);
    recalcular(grupoId);
    return json(route, 201, nueva);
  });

  await page.route(new RegExp(`${base}/opciones/[^/]+$`), (route) => {
    const metodo = route.request().method();
    const id = new URL(route.request().url()).pathname.split('/').at(-1)!;
    const indice = opciones.findIndex((o) => o.id === id);
    if (metodo === 'DELETE') {
      eliminaciones.push(id);
      if (indice < 0) return problema(route, 404, 'No encontrado', 'Opción no encontrada');
      const [eliminada] = opciones.splice(indice, 1);
      recalcular(eliminada.grupoId);
      return route.fulfill({ status: 204 });
    }
    if (metodo !== 'PUT') return route.fallback();
    const cuerpo = route.request().postDataJSON() as Record<string, unknown>;
    ediciones.push({ id, cuerpo });
    if (indice < 0) return problema(route, 404, 'No encontrado', 'Opción no encontrada');
    const opcion = opciones[indice];
    if (repetido(opcion.grupoId, cuerpo.nombre, id)) return conflictoNombre(route);
    Object.assign(opcion, {
      nombre: String(cuerpo.nombre).trim(),
      precioExtra: Number(cuerpo.precioExtra),
      orden: Number(cuerpo.orden),
    });
    return json(route, 200, opcion);
  });

  await page.route(new RegExp(`${base}/opciones/[^/]+/estado$`), (route) => {
    const id = new URL(route.request().url()).pathname.split('/').at(-2)!;
    const cuerpo = route.request().postDataJSON() as { activa: boolean };
    cambiosDeEstado.push({ id, cuerpo });
    const opcion = opciones.find((o) => o.id === id);
    if (!opcion) return problema(route, 404, 'No encontrado', 'Opción no encontrada');
    opcion.activa = cuerpo.activa;
    recalcular(opcion.grupoId);
    return json(route, 200, opcion);
  });

  return { opciones, altas, ediciones, cambiosDeEstado, eliminaciones };
}

export function opcion(
  parcial: Partial<OpcionSimulada> & Pick<OpcionSimulada, 'id' | 'grupoId' | 'nombre'>,
): OpcionSimulada {
  return { precioExtra: 0, orden: 1, activa: true, ...parcial };
}
