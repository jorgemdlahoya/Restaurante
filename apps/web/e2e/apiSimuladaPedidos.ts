import type { Page } from '@playwright/test';

// Ayudas de la suite simulada para el registro del pedido web (feature 015).

export type PedidoRegistradoSimulado = {
  id: string;
  numero: number;
  estado: string;
  total: number;
  /** 016: si el código salió por WhatsApp y, en modo de pruebas, el código. */
  codigoEnviado: boolean;
  codigoPrueba?: string;
};

export type RespuestaPedidoSimulada =
  | { tipo: 'registrado'; pedido: PedidoRegistradoSimulado; retrasoMs?: number }
  | { tipo: 'validacion'; errores: Record<string, string[]> }
  | {
      tipo: 'cambios';
      cambios: { indice: number; tipo: 'quitada' | 'precio'; precioAnterior?: number; precioNuevo?: number }[];
      total: number;
    }
  | { tipo: 'conflicto'; titulo: string; detalle: string }
  | { tipo: 'red' };

export type PeticionPedido = { cuerpo: Record<string, unknown>; autorizacion: string | undefined };

/**
 * Simula `POST /api/r/{slug}/s/{sucursal}/pedidos` con una cola de respuestas: cada petición consume la primera; la
 * última se repite cuando la cola se agota. Registra el cuerpo y la cabecera `authorization` de cada petición.
 */
export async function simularRegistroPedido(
  page: Page,
  slugRestaurante: string,
  slugSucursal: string,
  respuestas: RespuestaPedidoSimulada[],
) {
  const cola = [...respuestas];
  const peticiones: PeticionPedido[] = [];
  await page.route(new RegExp(`/api/r/${slugRestaurante}/s/${slugSucursal}/pedidos$`), async (route) => {
    if (route.request().method() !== 'POST') return route.fallback();
    peticiones.push({
      cuerpo: route.request().postDataJSON() as Record<string, unknown>,
      autorizacion: route.request().headers()['authorization'],
    });
    const respuesta = cola.length > 1 ? cola.shift()! : cola[0];
    switch (respuesta.tipo) {
      case 'registrado':
        if (respuesta.retrasoMs) await new Promise((r) => setTimeout(r, respuesta.retrasoMs));
        return route.fulfill({ status: 201, contentType: 'application/json', body: JSON.stringify(respuesta.pedido) });
      case 'validacion':
        return route.fulfill({
          status: 400,
          contentType: 'application/problem+json',
          body: JSON.stringify({ status: 400, title: 'Datos no válidos', errors: respuesta.errores }),
        });
      case 'cambios':
        return route.fulfill({
          status: 409,
          contentType: 'application/problem+json',
          body: JSON.stringify({
            status: 409,
            title: 'El pedido cambió',
            detail: 'Algunos platillos cambiaron',
            cambios: respuesta.cambios,
            total: respuesta.total,
          }),
        });
      case 'conflicto':
        return route.fulfill({
          status: 409,
          contentType: 'application/problem+json',
          body: JSON.stringify({ status: 409, title: respuesta.titulo, detail: respuesta.detalle }),
        });
      case 'red':
        return route.abort('failed');
    }
  });
  return { peticiones };
}

export function pedidoRegistrado(parcial: Partial<PedidoRegistradoSimulado> = {}): PedidoRegistradoSimulado {
  return { id: 'ped-1', numero: 7, estado: 'PendienteConfirmacion', total: 111.66, codigoEnviado: true, ...parcial };
}
