import { ErrorApi, pedirApi } from '../api/cliente';
import type { LineaPedido } from './carrito';

export type CambioPedido = {
  indice: number;
  tipo: 'quitada' | 'precio';
  precioAnterior?: number;
  precioNuevo?: number;
};

export type PedidoRegistrado = {
  id: string;
  numero: number;
  estado: string;
  total: number;
  codigoEnviado: boolean;
  /** Sólo en modo de pruebas (016). */
  codigoPrueba?: string;
};

export type VerificacionPedido = {
  venceEn: string;
  intentosRestantes: number;
  reenviosRestantes: number;
  ultimoEnvioFallido: boolean;
};

export type PedidoPublico = {
  numero: number;
  estado: string;
  total: number;
  telefonoTerminacion: string;
  verificacion: VerificacionPedido | null;
};

export type PedidoConfirmado = { numero: number; estado: string };

export type CodigoReenviado = {
  reenviosRestantes: number;
  venceEn: string;
  codigoEnviado: boolean;
  codigoPrueba?: string;
};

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

function rutaPedido(slug: string, sucursal: string, id: string): string {
  return `/api/r/${encodeURIComponent(slug)}/s/${encodeURIComponent(sucursal)}/pedidos/${encodeURIComponent(id)}`;
}

/** Consulta el pedido y su verificación (016/RF-15); endpoint anónimo: nunca se envía token. */
export function obtenerPedido(slug: string, sucursal: string, id: string): Promise<PedidoPublico> {
  return pedirApi<PedidoPublico>(rutaPedido(slug, sucursal, id));
}

/** Confirma el pedido con el código de 4 dígitos (016/RF-17); sin token. */
export function confirmarPedido(slug: string, sucursal: string, id: string, codigo: string): Promise<PedidoConfirmado> {
  return pedirApi<PedidoConfirmado>(`${rutaPedido(slug, sucursal, id)}/confirmacion`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ codigo }),
  });
}

/** Pide un código nuevo por WhatsApp (016/RF-17); sin token ni cuerpo. */
export function reenviarCodigo(slug: string, sucursal: string, id: string): Promise<CodigoReenviado> {
  return pedirApi<CodigoReenviado>(`${rutaPedido(slug, sucursal, id)}/codigo`, { method: 'POST' });
}

/** El cliente cancela su pedido (018/RF-15); sin token ni cuerpo. */
export function cancelarPedido(slug: string, sucursal: string, id: string): Promise<PedidoPublico> {
  return pedirApi<PedidoPublico>(`${rutaPedido(slug, sucursal, id)}/cancelacion`, { method: 'POST' });
}

/** Intentos que quedan según la extensión `intentosRestantes` del 400, o `null` si el error no la trae. */
export function intentosRestantes(error: ErrorApi): number | null {
  const valor = error.extensiones.intentosRestantes;
  return typeof valor === 'number' ? valor : null;
}
