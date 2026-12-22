import { ErrorApi } from '../api/cliente';
import { mensajeDeError } from '../menu/mensajeError';
import type { CanalPedido, EstadoPedido, MotivoCancelacion } from './apiTablero';

// Textos visibles del tablero (feature 017), compartidos por Cocina y Caja.

/** Motivos de cancelación de Caja, en el orden en que se muestran (018/RF-02). */
export const MOTIVOS_CANCELACION: { valor: MotivoCancelacion; texto: string }[] = [
  { valor: 'IngredienteAgotado', texto: 'Se agotó un ingrediente' },
  { valor: 'PedidoCliente', texto: 'El cliente lo pidió' },
  { valor: 'Duplicado', texto: 'Pedido duplicado' },
  { valor: 'SucursalNoAtiende', texto: 'La sucursal no puede atenderlo' },
  { valor: 'Otro', texto: 'Otro' },
];

/** Nombre visible de cada estado (`NombresEstado` del dominio). */
export const NOMBRES_ESTADO: Record<EstadoPedido, string> = {
  PendienteConfirmacion: 'Pendiente de confirmación',
  Confirmada: 'Nuevo',
  EnPreparacion: 'En preparación',
  ListaParaEntrega: 'Lista para entregar',
  Entregada: 'Entregada',
  Expirada: 'Expirada',
  Cancelada: 'Cancelada',
};

export const NOMBRES_CANAL: Record<CanalPedido, string> = { Web: 'Web', WhatsAppBot: 'WhatsApp' };

export const AVISO_SIN_CONEXION = 'Sin conexión en tiempo real. Reconectando…';

/** Hora `HH:mm` de un instante en la zona horaria de la sucursal. */
export function horaEnZona(iso: string, zonaHoraria: string): string {
  try {
    return new Intl.DateTimeFormat('es-MX', {
      timeZone: zonaHoraria,
      hour: '2-digit',
      minute: '2-digit',
      hourCycle: 'h23',
    }).format(new Date(iso));
  } catch {
    // Zona desconocida para el navegador: la hora local es mejor que nada.
    return new Intl.DateTimeFormat('es-MX', { hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }).format(new Date(iso));
  }
}

/** Minutos completos transcurridos desde `iso` hasta `ahora` (nunca negativos). */
export function minutosDesde(iso: string, ahora: number): number {
  return Math.max(0, Math.floor((ahora - new Date(iso).getTime()) / 60_000));
}

/** Mensaje de una acción fallida: el `detail` del servidor o un texto genérico. */
export function mensajeDeAccion(error: unknown): string {
  if (error instanceof ErrorApi && error.estado !== 403) return error.detalle ?? error.titulo;
  return mensajeDeError(error, 'No se pudo completar la acción. Inténtalo de nuevo.');
}

/** Genérico de una reimpresión fallida (030/RF-13). */
export const ERROR_REIMPRESION = 'No se pudo reimprimir el ticket.';

/** Aviso de reimpresión aceptada (030/RF-12). */
export const avisoReimpresion = (estacion: string) => `Reimpresión enviada a ${estacion}`;

/** Mensaje de una reimpresión fallida: el `detail` del servidor o el genérico (030/RF-13). */
export function mensajeDeReimpresion(error: unknown): string {
  if (error instanceof ErrorApi && error.estado !== 403) return error.detalle || ERROR_REIMPRESION;
  return mensajeDeError(error, ERROR_REIMPRESION);
}
