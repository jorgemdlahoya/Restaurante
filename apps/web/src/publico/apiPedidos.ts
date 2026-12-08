import { ErrorApi, pedirApi } from '../api/cliente';
import type { LineaPedido } from './carrito';

export type CambioPedido = {
  indice: number;
  tipo: 'quitada' | 'precio';
  precioAnterior?: number;
  precioNuevo?: number;
};

export type PedidoRegistrado = { id: string; numero: number; estado: string; total: number };

export type DatosPedido = {
  nombre: string;
  telefono: string;
  consentimiento: boolean;
  claveIdempotencia: string;
  lineas: LineaPedido[];
};

export const TITULO_PEDIDO_CAMBIO = 'El pedido cambió';

/** 409 "El pedido cambió" (015/RF-15): líneas quitadas o con otro precio, y el total de las líneas válidas. */
export class ErrorCambiosPedido extends Error {
  cambios: CambioPedido[];
  total: number;

  constructor(cambios: CambioPedido[], total: number) {
    super(TITULO_PEDIDO_CAMBIO);
    this.name = 'ErrorCambiosPedido';
    this.cambios = cambios;
    this.total = total;
  }
}

/**
 * Registra el pedido web (015/RF-01); endpoint anónimo: nunca se envía token. Lanza `ErrorCambiosPedido` ante el 409
 * "El pedido cambió" y `ErrorApi` en cualquier otro error.
 */
export async function registrarPedido(slug: string, sucursal: string, datos: DatosPedido): Promise<PedidoRegistrado> {
  const lineas = datos.lineas.map((l) => ({
    varianteId: l.varianteId,
    opcionIds: l.opcionIds,
    cantidad: l.cantidad,
    precioUnitario: l.precioUnitarioCentavos / 100,
  }));
  const totalVisto = datos.lineas.reduce((suma, l) => suma + l.precioUnitarioCentavos * l.cantidad, 0) / 100;
  try {
    return await pedirApi<PedidoRegistrado>(
      `/api/r/${encodeURIComponent(slug)}/s/${encodeURIComponent(sucursal)}/pedidos`,
      {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          nombre: datos.nombre,
          telefono: datos.telefono,
          consentimiento: datos.consentimiento,
          claveIdempotencia: datos.claveIdempotencia,
          totalVisto,
          lineas,
        }),
      },
    );
  } catch (error) {
    if (error instanceof ErrorApi && error.estado === 409 && error.titulo === TITULO_PEDIDO_CAMBIO) {
      const { cambios, total } = error.extensiones;
      throw new ErrorCambiosPedido(Array.isArray(cambios) ? (cambios as CambioPedido[]) : [], Number(total ?? 0));
    }
    throw error;
  }
}
