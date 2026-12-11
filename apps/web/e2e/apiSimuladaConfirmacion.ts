import type { Page } from '@playwright/test';

// Ayudas de la suite simulada para la confirmación del pedido web con código (feature 016).

export type VerificacionSimulada = {
  venceEn: string;
  intentosRestantes: number;
  reenviosRestantes: number;
  ultimoEnvioFallido: boolean;
};

export type PedidoPublicoSimulado = {
  numero: number;
  estado: string;
  total: number;
  telefonoTerminacion: string;
  verificacion: VerificacionSimulada | null;
};

export type RespuestaConsultaSimulada = { tipo: 'pedido'; pedido: PedidoPublicoSimulado } | { tipo: 'noEncontrado' };

export type RespuestaConfirmacionSimulada =
  | { tipo: 'confirmado'; numero: number }
  | { tipo: 'incorrecto'; detalle: string; intentosRestantes: number }
  | { tipo: 'formato'; detalle: string }
  | { tipo: 'conflicto'; detalle: string }
  | { tipo: 'red' };

export type RespuestaReenvioSimulada =
  | { tipo: 'reenviado'; reenviosRestantes: number; codigoEnviado?: boolean; codigoPrueba?: string }
  | { tipo: 'conflicto'; detalle: string }
  | { tipo: 'limite'; detalle: string }
  | { tipo: 'red' };

/** Respuesta de `POST …/pedidos/{id}/cancelacion` (018): el pedido cancelado, un 409 o un fallo de red. */
export type RespuestaCancelacionSimulada =
  | { tipo: 'cancelado'; pedido: PedidoPublicoSimulado }
  | { tipo: 'conflicto'; detalle: string }
  | { tipo: 'red' };

export type PeticionConfirmacion = { cuerpo: Record<string, unknown> | null; autorizacion: string | undefined };

/** Toma la primera respuesta de la cola; la última se repite cuando la cola se agota. */
function siguiente<T>(cola: T[]): T {
  return cola.length > 1 ? cola.shift()! : cola[0];
}

const problema = (status: number, cuerpo: Record<string, unknown>) => ({
  status,
  contentType: 'application/problem+json',
  body: JSON.stringify({ status, ...cuerpo }),
});

/**
 * Simula las tres rutas públicas del pedido `{id}`: `GET …/pedidos/{id}`, `POST …/pedidos/{id}/confirmacion` y
 * `POST …/pedidos/{id}/codigo`, cada una con su cola de respuestas. Registra cuerpo y cabecera `authorization`.
 */
export async function simularConfirmacion(
  page: Page,
  slugRestaurante: string,
  slugSucursal: string,
  id: string,
  opciones: {
    consulta: RespuestaConsultaSimulada[];
    confirmaciones?: RespuestaConfirmacionSimulada[];
    reenvios?: RespuestaReenvioSimulada[];
    cancelaciones?: RespuestaCancelacionSimulada[];
  },
) {
  const consultas = [...opciones.consulta];
  const confirmaciones = [...(opciones.confirmaciones ?? [{ tipo: 'red' } as const])];
  const reenvios = [...(opciones.reenvios ?? [{ tipo: 'red' } as const])];
  const cancelaciones = [...(opciones.cancelaciones ?? [{ tipo: 'red' } as const])];
  const peticiones = {
    consultas: [] as PeticionConfirmacion[],
    confirmaciones: [] as PeticionConfirmacion[],
    reenvios: [] as PeticionConfirmacion[],
    cancelaciones: [] as PeticionConfirmacion[],
  };
  const base = `/api/r/${slugRestaurante}/s/${slugSucursal}/pedidos/${id}`;

  await page.route(new RegExp(`${base}$`), (route) => {
    if (route.request().method() !== 'GET') return route.fallback();
    peticiones.consultas.push({ cuerpo: null, autorizacion: route.request().headers()['authorization'] });
    const respuesta = siguiente(consultas);
    if (respuesta.tipo === 'noEncontrado')
      return route.fulfill(problema(404, { title: 'No encontrado', detail: 'Pedido no encontrado' }));
    return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(respuesta.pedido) });
  });

  await page.route(new RegExp(`${base}/confirmacion$`), (route) => {
    if (route.request().method() !== 'POST') return route.fallback();
    peticiones.confirmaciones.push({
      cuerpo: route.request().postDataJSON() as Record<string, unknown>,
      autorizacion: route.request().headers()['authorization'],
    });
    const respuesta = siguiente(confirmaciones);
    switch (respuesta.tipo) {
      case 'confirmado':
        return route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify({ numero: respuesta.numero, estado: 'Confirmada' }),
        });
      case 'incorrecto':
        return route.fulfill(
          problema(400, {
            title: 'Datos no válidos',
            errors: { codigo: [respuesta.detalle] },
            intentosRestantes: respuesta.intentosRestantes,
          }),
        );
      case 'formato':
        return route.fulfill(problema(400, { title: 'Datos no válidos', errors: { codigo: [respuesta.detalle] } }));
      case 'conflicto':
        return route.fulfill(problema(409, { title: 'Conflicto', detail: respuesta.detalle }));
      case 'red':
        return route.abort('failed');
    }
  });

  await page.route(new RegExp(`${base}/codigo$`), (route) => {
    if (route.request().method() !== 'POST') return route.fallback();
    peticiones.reenvios.push({ cuerpo: null, autorizacion: route.request().headers()['authorization'] });
    const respuesta = siguiente(reenvios);
    switch (respuesta.tipo) {
      case 'reenviado':
        return route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify({
            reenviosRestantes: respuesta.reenviosRestantes,
            venceEn: new Date(Date.now() + 10 * 60_000).toISOString(),
            codigoEnviado: respuesta.codigoEnviado ?? true,
            ...(respuesta.codigoPrueba ? { codigoPrueba: respuesta.codigoPrueba } : {}),
          }),
        });
      case 'conflicto':
        return route.fulfill(problema(409, { title: 'Conflicto', detail: respuesta.detalle }));
      case 'limite':
        return route.fulfill(problema(429, { title: 'Demasiadas solicitudes', detail: respuesta.detalle }));
      case 'red':
        return route.abort('failed');
    }
  });

  await page.route(new RegExp(`${base}/cancelacion$`), (route) => {
    if (route.request().method() !== 'POST') return route.fallback();
    peticiones.cancelaciones.push({
      cuerpo: (route.request().postDataJSON() as Record<string, unknown> | null) ?? null,
      autorizacion: route.request().headers()['authorization'],
    });
    const respuesta = siguiente(cancelaciones);
    switch (respuesta.tipo) {
      case 'cancelado':
        return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(respuesta.pedido) });
      case 'conflicto':
        return route.fulfill(problema(409, { title: 'Conflicto', detail: respuesta.detalle }));
      case 'red':
        return route.abort('failed');
    }
  });

  return { peticiones };
}

export function verificacion(parcial: Partial<VerificacionSimulada> = {}): VerificacionSimulada {
  return {
    venceEn: new Date(Date.now() + 10 * 60_000).toISOString(),
    intentosRestantes: 3,
    reenviosRestantes: 3,
    ultimoEnvioFallido: false,
    ...parcial,
  };
}

export function pedidoPublico(parcial: Partial<PedidoPublicoSimulado> = {}): PedidoPublicoSimulado {
  return {
    numero: 7,
    estado: 'PendienteConfirmacion',
    total: 111.66,
    telefonoTerminacion: '5678',
    verificacion: verificacion(),
    ...parcial,
  };
}

export const consultaDe = (pedido: PedidoPublicoSimulado): RespuestaConsultaSimulada => ({ tipo: 'pedido', pedido });
