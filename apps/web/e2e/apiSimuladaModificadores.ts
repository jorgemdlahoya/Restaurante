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
  /** 011/RF-13: opciones activas no eliminadas y si el grupo está completo. */
  opcionesActivas: number;
  completo: boolean;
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
      opcionesActivas: 0,
      completo: false,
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
    grupos[indice].completo = estaCompleto(grupos[indice]);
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

export type GruposDePlatilloSimulados = {
  platillo: GrupoSimulado[];
  variantes: { varianteId: string; nombre: string; grupos: GrupoSimulado[] }[];
};

type OpcionesVinculos = {
  /** Si se indica, todo POST de vínculo responde 409 con este detalle (para probar el aviso). */
  conflictoAlVincular?: string;
};

/**
 * Simula los vínculos de un platillo con estado en memoria: GET `/platillos/{id}/grupos-modificadores`, POST y
 * DELETE de vínculos de platillo y de variante (`/variantes/{id}/grupos-modificadores[/{grupoId}]`). Vincular al
 * platillo absorbe los vínculos de sus variantes con el mismo grupo, como el servidor. `catalogo` es la lista de la
 * que se toman los grupos vinculados (registrar después de `simularGrupos`).
 */
export async function simularGruposDePlatillo(
  page: Page,
  slugRestaurante: string,
  platilloId: string,
  inicial: GruposDePlatilloSimulados,
  catalogo: GrupoSimulado[],
  opciones: OpcionesVinculos = {},
) {
  const estado: GruposDePlatilloSimulados = {
    platillo: [...inicial.platillo],
    variantes: inicial.variantes.map((v) => ({ ...v, grupos: [...v.grupos] })),
  };
  const vinculos: { destino: string; cuerpo: unknown }[] = [];
  const desvinculos: { destino: string; grupoId: string }[] = [];
  const base = `/api/r/${slugRestaurante}`;

  function conflicto(route: Route, detalle: string) {
    return problema(route, 409, 'Conflicto', detalle);
  }

  await page.route(new RegExp(`${base}/platillos/${platilloId}/grupos-modificadores(/[^/]+)?$`), (route) => {
    const metodo = route.request().method();
    const partes = new URL(route.request().url()).pathname.split('/');
    if (metodo === 'GET') return json(route, 200, estado);
    if (metodo === 'DELETE') {
      const grupoId = partes.at(-1)!;
      desvinculos.push({ destino: 'platillo', grupoId });
      estado.platillo = estado.platillo.filter((g) => g.id !== grupoId);
      return route.fulfill({ status: 204 });
    }
    const cuerpo = route.request().postDataJSON() as { grupoId: string };
    vinculos.push({ destino: 'platillo', cuerpo });
    if (opciones.conflictoAlVincular) return conflicto(route, opciones.conflictoAlVincular);
    if (estado.platillo.some((g) => g.id === cuerpo.grupoId)) return conflicto(route, 'El grupo ya está vinculado');
    const g = catalogo.find((c) => c.id === cuerpo.grupoId);
    if (!g) return problema(route, 404, 'No encontrado', 'Grupo no encontrado');
    estado.platillo.push(g);
    for (const v of estado.variantes) v.grupos = v.grupos.filter((x) => x.id !== g.id);
    return route.fulfill({ status: 201 });
  });

  await page.route(new RegExp(`${base}/variantes/[^/]+/grupos-modificadores(/[^/]+)?$`), (route) => {
    const metodo = route.request().method();
    const partes = new URL(route.request().url()).pathname.split('/');
    const indice = partes.indexOf('variantes');
    const variante = estado.variantes.find((v) => v.varianteId === partes[indice + 1]);
    if (!variante) return problema(route, 404, 'No encontrado', 'Variante no encontrada');
    if (metodo === 'DELETE') {
      const grupoId = partes.at(-1)!;
      desvinculos.push({ destino: variante.varianteId, grupoId });
      variante.grupos = variante.grupos.filter((g) => g.id !== grupoId);
      return route.fulfill({ status: 204 });
    }
    const cuerpo = route.request().postDataJSON() as { grupoId: string };
    vinculos.push({ destino: variante.varianteId, cuerpo });
    if (opciones.conflictoAlVincular) return conflicto(route, opciones.conflictoAlVincular);
    if (estado.platillo.some((g) => g.id === cuerpo.grupoId)) return conflicto(route, 'El grupo ya aplica a todo el platillo');
    if (variante.grupos.some((g) => g.id === cuerpo.grupoId)) return conflicto(route, 'El grupo ya está vinculado');
    const g = catalogo.find((c) => c.id === cuerpo.grupoId);
    if (!g) return problema(route, 404, 'No encontrado', 'Grupo no encontrado');
    variante.grupos.push(g);
    return route.fulfill({ status: 201 });
  });

  return { estado, vinculos, desvinculos };
}

export function grupo(
  parcial: Partial<GrupoSimulado> & Pick<GrupoSimulado, 'id' | 'nombre' | 'minimo' | 'maximo'>,
): GrupoSimulado {
  // Por omisión el grupo tiene las opciones activas justas para estar completo (011/RF-12).
  const opcionesActivas = parcial.opcionesActivas ?? Math.max(parcial.minimo, 1);
  return {
    esObligatorio: parcial.minimo > 0,
    activo: true,
    platillosQueLoUsan: 0,
    completo: estaCompleto({ minimo: parcial.minimo, opcionesActivas }),
    ...parcial,
    opcionesActivas,
  };
}

/** 011/RF-12: al menos una opción activa y al menos tantas como el mínimo. */
export function estaCompleto(g: Pick<GrupoSimulado, 'minimo' | 'opcionesActivas'>): boolean {
  return g.opcionesActivas >= Math.max(g.minimo, 1);
}
