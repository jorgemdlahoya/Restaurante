import type { Page, Route } from '@playwright/test';

// Ayudas de la suite simulada para los grupos de modificadores (feature 009).

export type GrupoSimulado = {
  id: string;
  nombre: string;
  minimo: number;
  maximo: number;
  esObligatorio: boolean;
  activo: boolean;
  platillosQueLoUsan: number;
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

function ordenados(grupos: GrupoSimulado[]) {
  return [...grupos].sort((a, b) => a.nombre.localeCompare(b.nombre));
}

/**
 * Simula el catálogo `/grupos-modificadores` con estado en memoria: GET (ordenado por nombre), POST, PUT `/{id}`,
 * PUT `/{id}/estado` y DELETE `/{id}`. Un DELETE de un grupo con `platillosQueLoUsan > 0` responde 409 como el
 * servidor. Registra los cuerpos de cada petición.
 */
export async function simularGrupos(page: Page, slugRestaurante: string, iniciales: GrupoSimulado[]) {
  const grupos = iniciales.map((g) => ({ ...g }));
  const altas: Record<string, unknown>[] = [];
  const ediciones: { id: string; cuerpo: Record<string, unknown> }[] = [];
  const cambiosDeEstado: { id: string; cuerpo: unknown }[] = [];
  const eliminaciones: string[] = [];
  const base = `/api/r/${slugRestaurante}/grupos-modificadores`;

  await page.route(new RegExp(`${base}$`), (route) => {
    if (route.request().method() === 'GET') return json(route, 200, ordenados(grupos));
    const cuerpo = route.request().postDataJSON() as Record<string, unknown>;
    altas.push(cuerpo);
    const minimo = Number(cuerpo.minimo);
    const nuevo: GrupoSimulado = {
      id: `grupo-nuevo-${altas.length}`,
      nombre: String(cuerpo.nombre).trim(),
      minimo,
      maximo: Number(cuerpo.maximo),
      esObligatorio: minimo > 0,
      activo: true,
      platillosQueLoUsan: 0,
    };
    grupos.push(nuevo);
    return json(route, 201, nuevo);
  });

  await page.route(new RegExp(`${base}/[^/]+$`), (route) => {
    const metodo = route.request().method();
    const id = new URL(route.request().url()).pathname.split('/').at(-1)!;
    const indice = grupos.findIndex((g) => g.id === id);
    if (metodo === 'DELETE') {
      eliminaciones.push(id);
      if (indice < 0) return problema(route, 404, 'No encontrado', 'Grupo no encontrado');
      if (grupos[indice].platillosQueLoUsan > 0) {
        return problema(route, 409, 'Conflicto', 'El grupo está en uso: desvincúlalo primero o desactívalo');
      }
      grupos.splice(indice, 1);
      return route.fulfill({ status: 204 });
    }
    if (metodo !== 'PUT') return route.fallback();
    const cuerpo = route.request().postDataJSON() as Record<string, unknown>;
    ediciones.push({ id, cuerpo });
    if (indice < 0) return problema(route, 404, 'No encontrado', 'Grupo no encontrado');
    const minimo = Number(cuerpo.minimo);
    Object.assign(grupos[indice], {
      nombre: String(cuerpo.nombre).trim(),
      minimo,
      maximo: Number(cuerpo.maximo),
      esObligatorio: minimo > 0,
    });
    return json(route, 200, grupos[indice]);
  });

  await page.route(new RegExp(`${base}/[^/]+/estado$`), (route) => {
    const id = new URL(route.request().url()).pathname.split('/').at(-2)!;
    const cuerpo = route.request().postDataJSON() as { activo: boolean };
    cambiosDeEstado.push({ id, cuerpo });
    const grupo = grupos.find((g) => g.id === id);
    if (!grupo) return problema(route, 404, 'No encontrado', 'Grupo no encontrado');
    grupo.activo = cuerpo.activo;
    return json(route, 200, grupo);
  });

  return { grupos, altas, ediciones, cambiosDeEstado, eliminaciones };
}

export function grupo(
  parcial: Partial<GrupoSimulado> & Pick<GrupoSimulado, 'id' | 'nombre' | 'minimo' | 'maximo'>,
): GrupoSimulado {
  return { esObligatorio: parcial.minimo > 0, activo: true, platillosQueLoUsan: 0, ...parcial };
}
