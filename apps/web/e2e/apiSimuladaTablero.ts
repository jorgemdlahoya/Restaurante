import type { Page, Route } from '@playwright/test';

// Ayudas de la suite simulada para el tablero de Caja y Cocina (feature 017).

export type EstadoPedidoSimulado =
  | 'PendienteConfirmacion'
  | 'Confirmada'
  | 'EnPreparacion'
  | 'ListaParaEntrega'
  | 'Entregada'
  | 'Expirada'
  | 'Cancelada';

export type PedidoTableroSimulado = {
  id: string;
  numero: number;
  canal: 'Web' | 'WhatsAppBot';
  estado: EstadoPedidoSimulado;
  creadoEn: string;
  lineas: {
    cantidad: number;
    nombrePlatillo: string;
    nombreVariante: string;
    opciones: { nombreGrupo: string; nombreOpcion: string }[];
  }[];
  nombreCliente: string;
  telefonoCliente: string;
  total: number;
  pagado: boolean;
  pagadoEn: string | null;
  /** El aviso de orden lista por WhatsApp falló (020); sólo lo devuelve la vista Caja. */
  avisoListaFallido: boolean;
};

/** Respuesta forzada para la siguiente acción (se consumen en orden). */
export type RespuestaAccionSimulada = { status: number; title: string; detail: string };

export type OpcionesTablero = {
  pedidos: PedidoTableroSimulado[];
  /** Cola de respuestas de error para las acciones; vacía = la acción se aplica al estado. */
  acciones?: RespuestaAccionSimulada[];
  zonaHoraria?: string;
  /** Resultado del aviso por WhatsApp de la cancelación (018); por defecto `true`. */
  avisoEnviado?: boolean;
};

export type PeticionTablero = { metodo: string; ruta: string; cuerpo?: unknown };

const ACTIVOS_COCINA: EstadoPedidoSimulado[] = ['Confirmada', 'EnPreparacion'];
const ACTIVOS_CAJA: EstadoPedidoSimulado[] = ['Confirmada', 'EnPreparacion', 'ListaParaEntrega'];

function json(route: Route, status: number, cuerpo: unknown) {
  return route.fulfill({ status, contentType: 'application/json', body: JSON.stringify(cuerpo) });
}

/** Pedido de prueba con valores por defecto razonables (estado `Confirmada`, sin pagar). */
export function pedidoTablero(parcial: Partial<PedidoTableroSimulado> & Pick<PedidoTableroSimulado, 'id' | 'numero'>): PedidoTableroSimulado {
  return {
    canal: 'Web',
    estado: 'Confirmada',
    creadoEn: '2026-12-10T19:30:00Z',
    lineas: [{ cantidad: 1, nombrePlatillo: 'Pozole rojo', nombreVariante: 'Grande', opciones: [] }],
    nombreCliente: 'Lucía Pérez',
    telefonoCliente: '5512345678',
    total: 150,
    pagado: false,
    pagadoEn: null,
    avisoListaFallido: false,
    ...parcial,
  };
}

export const pedidoCocina = pedidoTablero;
export const pedidoCaja = pedidoTablero;

/**
 * Simula `/api/r/{slug}/s/{sucursal}/tablero/*` con estado en memoria compartido por las dos vistas:
 * `GET cocina` y `GET caja` (orden por `creadoEn` ascendente) y las acciones `POST pedidos/{id}/…` (incluida `reimpresion`, 030).
 * Devuelve el registro de peticiones y funciones para cambiar el estado durante la prueba.
 */
async function simularTablero(page: Page, slug: string, sucursal: string, opciones: OpcionesTablero) {
  const pedidos = structuredClone(opciones.pedidos);
  const errores = [...(opciones.acciones ?? [])];
  const zonaHoraria = opciones.zonaHoraria ?? 'America/Mexico_City';
  const peticiones: PeticionTablero[] = [];
  const base = `/api/r/${slug}/s/${sucursal}/tablero`;

  const ordenados = (estados: EstadoPedidoSimulado[]) =>
    pedidos.filter((p) => estados.includes(p.estado)).sort((a, b) => a.creadoEn.localeCompare(b.creadoEn));

  await page.route(new RegExp(`${base}/(cocina|caja)$`), (route) => {
    const vista = new URL(route.request().url()).pathname.split('/').at(-1)!;
    peticiones.push({ metodo: 'GET', ruta: vista });
    if (vista === 'cocina') {
      return json(route, 200, {
        zonaHoraria,
        pedidos: ordenados(ACTIVOS_COCINA).map(({ id, numero, canal, estado, creadoEn, lineas }) => ({
          id, numero, canal, estado, creadoEn, lineas,
        })),
      });
    }
    return json(route, 200, {
      zonaHoraria,
      pedidos: ordenados(ACTIVOS_CAJA).map(
        ({ id, numero, canal, estado, creadoEn, nombreCliente, telefonoCliente, total, pagado, pagadoEn, avisoListaFallido }) => ({
          id, numero, canal, estado, creadoEn, nombreCliente, telefonoCliente, total, pagado, pagadoEn, avisoListaFallido,
        }),
      ),
    });
  });

  await page.route(new RegExp(`${base}/pedidos/([^/]+)/(preparacion|lista|pago|entrega|cancelacion|reimpresion)$`), async (route) => {
    if (route.request().method() !== 'POST') return route.fallback();
    const partes = new URL(route.request().url()).pathname.split('/');
    const [id, accion] = [partes.at(-2)!, partes.at(-1)!];
    if (accion === 'cancelacion' || accion === 'reimpresion') {
      peticiones.push({ metodo: 'POST', ruta: `${id}/${accion}`, cuerpo: route.request().postDataJSON() });
    } else {
      peticiones.push({ metodo: 'POST', ruta: `${id}/${accion}` });
    }
    const error = errores.shift();
    if (error) {
      return route.fulfill({
        status: error.status,
        contentType: 'application/problem+json',
        body: JSON.stringify(error),
      });
    }
    const pedido = pedidos.find((p) => p.id === id);
    if (!pedido) return json(route, 404, { status: 404, title: 'No encontrado', detail: 'Pedido no encontrado' });
    if (accion === 'reimpresion') {
      // 030: la reimpresión no cambia el pedido; responde el trabajo creado.
      const { estacion } = route.request().postDataJSON() as { estacion: string };
      return json(route, 200, { trabajoId: `t-${id}-${peticiones.length}`, pedidoId: id, estacion });
    }
    if (accion === 'preparacion') pedido.estado = 'EnPreparacion';
    if (accion === 'lista') pedido.estado = 'ListaParaEntrega';
    if (accion === 'pago') {
      pedido.pagado = true;
      pedido.pagadoEn = '2026-12-10T19:45:00Z';
    }
    if (accion === 'entrega') pedido.estado = 'Entregada';
    if (accion === 'cancelacion') {
      pedido.estado = 'Cancelada';
      return json(route, 200, { id, estado: pedido.estado, pagado: pedido.pagado, avisoEnviado: opciones.avisoEnviado ?? true });
    }
    return json(route, 200, { id, estado: pedido.estado, pagado: pedido.pagado, pagadoEn: pedido.pagadoEn });
  });

  return {
    peticiones,
    /** Agrega un pedido al estado (p. ej. uno confirmado mientras el tablero está abierto). */
    agregar(pedido: PedidoTableroSimulado) {
      pedidos.push(structuredClone(pedido));
    },
    /** Cambia campos de un pedido existente. */
    actualizar(id: string, cambios: Partial<PedidoTableroSimulado>) {
      Object.assign(pedidos.find((p) => p.id === id)!, cambios);
    },
  };
}

export const simularTableroCocina = simularTablero;
export const simularTableroCaja = simularTablero;
