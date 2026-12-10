import { pedirApi } from '../api/cliente';

// Tablero de Caja y Cocina (feature 017): lectura de cada vista y acciones sobre un pedido.

/** Canal del pedido: nombre del enum del servidor. */
export type CanalPedido = 'Web' | 'WhatsAppBot';

/** Estado del pedido: nombre del enum del servidor. */
export type EstadoPedido =
  | 'PendienteConfirmacion'
  | 'Confirmada'
  | 'EnPreparacion'
  | 'ListaParaEntrega'
  | 'Entregada'
  | 'Cancelada'
  | 'Expirada';

export type OpcionCocina = { nombreGrupo: string; nombreOpcion: string };
export type LineaCocina = {
  cantidad: number;
  nombrePlatillo: string;
  nombreVariante: string;
  opciones: OpcionCocina[];
};
export type PedidoCocina = {
  id: string;
  numero: number;
  canal: CanalPedido;
  estado: EstadoPedido;
  creadoEn: string;
  lineas: LineaCocina[];
};
export type TableroCocina = { zonaHoraria: string; pedidos: PedidoCocina[] };

export type PedidoCaja = {
  id: string;
  numero: number;
  canal: CanalPedido;
  estado: EstadoPedido;
  creadoEn: string;
  nombreCliente: string;
  telefonoCliente: string;
  total: number;
  pagado: boolean;
  pagadoEn: string | null;
};
export type TableroCaja = { zonaHoraria: string; pedidos: PedidoCaja[] };

/** Respuesta de cualquier acción sobre un pedido. */
export type AccionTablero = { id: string; estado: EstadoPedido; pagado: boolean; pagadoEn: string | null };

export type VistaTablero = 'cocina' | 'caja';

/** Clave de consulta de una vista del tablero de una sucursal. */
export const claveTablero = (vista: VistaTablero, slugRestaurante: string, slugSucursal: string) => [
  'tablero',
  vista,
  slugRestaurante,
  slugSucursal,
];

const raiz = (slug: string, sucursal: string) =>
  `/api/r/${encodeURIComponent(slug)}/s/${encodeURIComponent(sucursal)}/tablero`;

export function obtenerCocina(token: string, slug: string, sucursal: string): Promise<TableroCocina> {
  return pedirApi<TableroCocina>(`${raiz(slug, sucursal)}/cocina`, { token });
}

export function obtenerCaja(token: string, slug: string, sucursal: string): Promise<TableroCaja> {
  return pedirApi<TableroCaja>(`${raiz(slug, sucursal)}/caja`, { token });
}

function accionar(token: string, slug: string, sucursal: string, id: string, accion: string): Promise<AccionTablero> {
  return pedirApi<AccionTablero>(`${raiz(slug, sucursal)}/pedidos/${encodeURIComponent(id)}/${accion}`, {
    method: 'POST',
    token,
  });
}

/** Confirmada → EnPreparacion (RF-06). */
export const iniciarPreparacion = (token: string, slug: string, sucursal: string, id: string) =>
  accionar(token, slug, sucursal, id, 'preparacion');

/** EnPreparacion → ListaParaEntrega (RF-07). */
export const marcarLista = (token: string, slug: string, sucursal: string, id: string) =>
  accionar(token, slug, sucursal, id, 'lista');

/** Registra el cobro del pedido (RF-13). */
export const marcarPagado = (token: string, slug: string, sucursal: string, id: string) =>
  accionar(token, slug, sucursal, id, 'pago');

/** ListaParaEntrega → Entregada (RF-14). */
export const entregar = (token: string, slug: string, sucursal: string, id: string) =>
  accionar(token, slug, sucursal, id, 'entrega');
