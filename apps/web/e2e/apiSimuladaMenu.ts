import type { Page } from '@playwright/test';

// Ayudas de la suite simulada para el menú público de una sucursal (feature 012).

export type OpcionSimulada = { id: string; nombre: string; precioExtra: number };
export type GrupoSimuladoPublico = {
  id: string;
  nombre: string;
  minimo: number;
  maximo: number;
  esObligatorio: boolean;
  opciones: OpcionSimulada[];
};
export type VarianteSimuladaPublica = { id: string; nombre: string; precio: number; grupos: GrupoSimuladoPublico[] };

export type PlatilloPublicoSimulado =
  | { id: string; nombre: string; descripcion: string | null; tipo: 'simple'; varianteId: string; precio: number }
  | {
      id: string;
      nombre: string;
      descripcion: string | null;
      tipo: 'configurable';
      precioDesde: number;
      // 013: detalle para el panel "Elegir".
      ingredientes: string[];
      grupos: GrupoSimuladoPublico[];
      variantes: VarianteSimuladaPublica[];
    };

export type MenuPublicoSimulado = {
  categorias: { id: string; nombre: string; platillos: PlatilloPublicoSimulado[] }[];
};

/**
 * Simula `GET /api/r/{slug}/s/{sucursal}/menu` con el menú dado (ya ordenado como el servidor) o con un error
 * (`{ estado: 404 | 500 }`). Se puede cambiar el menú durante la prueba con `fijar`. Registra la cabecera
 * `authorization` de cada petición para comprobar que va sin token.
 */
export async function simularMenu(
  page: Page,
  slugRestaurante: string,
  slugSucursal: string,
  inicial: MenuPublicoSimulado | { estado: number },
) {
  let respuesta = inicial;
  const peticiones: { autorizacion: string | undefined }[] = [];
  await page.route(new RegExp(`/api/r/${slugRestaurante}/s/${slugSucursal}/menu$`), (route) => {
    peticiones.push({ autorizacion: route.request().headers()['authorization'] });
    if ('estado' in respuesta) {
      const status = respuesta.estado;
      const detail = status === 404 ? 'Sucursal no disponible' : 'Error interno';
      return route.fulfill({
        status,
        contentType: 'application/problem+json',
        body: JSON.stringify({ status, title: status === 404 ? 'No encontrado' : 'Error', detail }),
      });
    }
    return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(respuesta) });
  });
  return {
    peticiones,
    fijar(nuevo: MenuPublicoSimulado | { estado: number }) {
      respuesta = nuevo;
    },
  };
}

export function platilloSimple(
  parcial: { id: string; nombre: string; precio: number; varianteId?: string; descripcion?: string | null },
): PlatilloPublicoSimulado {
  return {
    descripcion: null,
    varianteId: `v-${parcial.id}`,
    ...parcial,
    tipo: 'simple',
  };
}

export function platilloConfigurable(parcial: {
  id: string;
  nombre: string;
  precioDesde: number;
  descripcion?: string | null;
  ingredientes?: string[];
  grupos?: GrupoSimuladoPublico[];
  variantes?: VarianteSimuladaPublica[];
}): PlatilloPublicoSimulado {
  return { descripcion: null, ingredientes: [], grupos: [], variantes: [], ...parcial, tipo: 'configurable' };
}

export function grupoPublico(
  parcial: Omit<GrupoSimuladoPublico, 'esObligatorio'> & { esObligatorio?: boolean },
): GrupoSimuladoPublico {
  return { esObligatorio: parcial.minimo > 0, ...parcial };
}
