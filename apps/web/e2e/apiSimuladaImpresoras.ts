import type { Page, Route } from '@playwright/test';

// Ayudas de la suite simulada para las impresoras por sucursal (feature 021).

export type ImpresoraSimulada = {
  id: string;
  nombre: string;
  ancho: 58 | 80;
  estaciones: ('Mostrador' | 'Cocina')[];
};

type CuerpoImpresora = { nombre?: string; ancho?: number | null; estaciones?: string[] };

function json(route: Route, status: number, cuerpo: unknown) {
  return route.fulfill({ status, contentType: 'application/json', body: JSON.stringify(cuerpo) });
}

function problema(route: Route, status: number, cuerpo: Record<string, unknown>) {
  return route.fulfill({ status, contentType: 'application/problem+json', body: JSON.stringify({ status, ...cuerpo }) });
}

const ORDEN_ESTACIONES = ['Mostrador', 'Cocina'] as const;

function ordenar(lista: ImpresoraSimulada[]) {
  return [...lista].sort((a, b) => a.nombre.localeCompare(b.nombre, 'es', { sensitivity: 'base' }));
}

/**
 * Simula `…/s/{sucursal}/impresoras` (GET, POST, PUT, DELETE y POST …/codigo) con estado por sucursal. Valida como
 * el servidor (nombre 1–60, ancho 58/80, al menos una estación) y responde 409 con el nombre repetido. Cada alta o
 * regeneración devuelve un código distinto (`codigo-1`, `codigo-2`…). Registra las peticiones de escritura.
 */
export async function simularImpresoras(
  page: Page,
  slugRestaurante: string,
  porSucursal: Record<string, ImpresoraSimulada[]>,
) {
  const estado: Record<string, ImpresoraSimulada[]> = structuredClone(porSucursal);
  const escrituras: { metodo: string; sucursal: string; ruta: string; cuerpo: unknown }[] = [];
  let codigos = 0;
  let ids = 0;

  function validar(route: Route, sucursal: string, cuerpo: CuerpoImpresora, excepto?: string) {
    const nombre = (cuerpo.nombre ?? '').trim();
    const errores: Record<string, string[]> = {};
    if (nombre.length === 0 || nombre.length > 60) errores.nombre = ['El nombre debe tener entre 1 y 60 caracteres.'];
    if (cuerpo.ancho != null && cuerpo.ancho !== 58 && cuerpo.ancho !== 80) errores.ancho = ['El ancho debe ser 58 u 80.'];
    const estaciones = cuerpo.estaciones ?? [];
    if (estaciones.length === 0) errores.estaciones = ['Elige al menos una estación.'];
    if (Object.keys(errores).length > 0) {
      return { respuesta: problema(route, 400, { title: 'Datos inválidos', errors: errores }) };
    }
    const repetida = (estado[sucursal] ?? []).some(
      (i) => i.id !== excepto && i.nombre.toLowerCase() === nombre.toLowerCase(),
    );
    if (repetida) {
      return {
        respuesta: problema(route, 409, {
          title: 'Conflicto',
          detail: 'Ya existe una impresora con ese nombre en la sucursal.',
        }),
      };
    }
    return {
      datos: {
        nombre,
        ancho: (cuerpo.ancho ?? 58) as 58 | 80,
        estaciones: ORDEN_ESTACIONES.filter((e) => estaciones.includes(e)),
      },
    };
  }

  await page.route(new RegExp(`/api/r/${slugRestaurante}/s/([^/]+)/impresoras(/[^/]+)?(/codigo)?$`), (route) => {
    const peticion = route.request();
    const partes = new URL(peticion.url()).pathname.split('/');
    const indice = partes.indexOf('impresoras');
    const sucursal = partes[indice - 1];
    const id = partes[indice + 1];
    const esCodigo = partes[indice + 2] === 'codigo';
    const metodo = peticion.method();
    const lista = estado[sucursal];
    if (!lista) {
      return problema(route, 404, {
        title: 'Sucursal no disponible',
        detail: 'La dirección no corresponde a una sucursal de este restaurante.',
      });
    }
    if (metodo === 'GET') return json(route, 200, ordenar(lista));

    const cuerpo = metodo === 'POST' || metodo === 'PUT' ? (peticion.postDataJSON() as CuerpoImpresora | null) : null;
    escrituras.push({ metodo, sucursal, ruta: partes.slice(indice).join('/'), cuerpo });

    if (metodo === 'POST' && !id) {
      const { respuesta, datos } = validar(route, sucursal, cuerpo ?? {});
      if (respuesta) return respuesta;
      const nueva: ImpresoraSimulada = { id: `imp-nueva-${++ids}`, ...datos! };
      lista.push(nueva);
      return json(route, 201, { ...nueva, codigoVinculacion: `codigo-${++codigos}` });
    }

    const impresora = lista.find((i) => i.id === id);
    if (!impresora) return problema(route, 404, { title: 'No encontrado', detail: 'Impresora no encontrada.' });

    if (metodo === 'POST' && esCodigo) {
      return json(route, 200, { ...impresora, codigoVinculacion: `codigo-${++codigos}` });
    }
    if (metodo === 'PUT') {
      const { respuesta, datos } = validar(route, sucursal, cuerpo ?? {}, id);
      if (respuesta) return respuesta;
      Object.assign(impresora, datos);
      return json(route, 200, impresora);
    }
    if (metodo === 'DELETE') {
      estado[sucursal] = lista.filter((i) => i.id !== id);
      return route.fulfill({ status: 204 });
    }
    return route.fallback();
  });

  return { estado, escrituras };
}

export function impresora(parcial: Partial<ImpresoraSimulada> & Pick<ImpresoraSimulada, 'id' | 'nombre'>): ImpresoraSimulada {
  return { ancho: 58, estaciones: ['Mostrador', 'Cocina'], ...parcial };
}
