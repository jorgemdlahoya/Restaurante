import { afterEach, describe, expect, it, vi } from 'vitest';
import {
  cancelarPedido,
  claveTablero,
  entregar,
  iniciarPreparacion,
  marcarLista,
  marcarPagado,
  obtenerCaja,
  obtenerCocina,
  reimprimir,
} from './apiTablero';

afterEach(() => vi.unstubAllGlobals());

function simular(cuerpo: unknown) {
  const fetchMock = vi
    .fn()
    .mockResolvedValue(new Response(JSON.stringify(cuerpo), { status: 200, headers: { 'Content-Type': 'application/json' } }));
  vi.stubGlobal('fetch', fetchMock);
  return fetchMock;
}

const accion = { id: 'p 1', estado: 'EnPreparacion', pagado: false, pagadoEn: null };

function verificar(fetchMock: ReturnType<typeof simular>, url: string, metodo: string) {
  const [ruta, init] = fetchMock.mock.calls[0] as [string, RequestInit];
  expect(ruta).toBe(url);
  expect((init.method ?? 'GET').toUpperCase()).toBe(metodo);
  expect(new Headers(init.headers).get('Authorization')).toBe('Bearer tok');
}

describe('apiTablero', () => {
  it('017/RF-01: obtenerCocina pide GET …/tablero/cocina con el token', async () => {
    const tablero = { zonaHoraria: 'America/Mexico_City', pedidos: [] };
    const f = simular(tablero);
    expect(await obtenerCocina('tok', 'mi rest', 'suc/1')).toEqual(tablero);
    verificar(f, '/api/r/mi%20rest/s/suc%2F1/tablero/cocina', 'GET');
  });

  it('017/RF-10: obtenerCaja pide GET …/tablero/caja', async () => {
    const f = simular({ zonaHoraria: 'UTC', pedidos: [] });
    await obtenerCaja('tok', 'r', 's');
    verificar(f, '/api/r/r/s/s/tablero/caja', 'GET');
  });

  it('017/RF-06: iniciarPreparacion hace POST …/preparacion', async () => {
    const f = simular(accion);
    expect(await iniciarPreparacion('tok', 'r', 's', 'p 1')).toEqual(accion);
    verificar(f, '/api/r/r/s/s/tablero/pedidos/p%201/preparacion', 'POST');
  });

  it('017/RF-07: marcarLista hace POST …/lista', async () => {
    const f = simular(accion);
    await marcarLista('tok', 'r', 's', 'p1');
    verificar(f, '/api/r/r/s/s/tablero/pedidos/p1/lista', 'POST');
  });

  it('017/RF-13: marcarPagado hace POST …/pago', async () => {
    const f = simular(accion);
    await marcarPagado('tok', 'r', 's', 'p1');
    verificar(f, '/api/r/r/s/s/tablero/pedidos/p1/pago', 'POST');
  });

  it('017/RF-14: entregar hace POST …/entrega', async () => {
    const f = simular(accion);
    await entregar('tok', 'r', 's', 'p1');
    verificar(f, '/api/r/r/s/s/tablero/pedidos/p1/entrega', 'POST');
  });

  it('018/RF-04: cancelarPedido del tablero hace POST a …/tablero/pedidos/{id}/cancelacion con el token y el cuerpo', async () => {
    const respuesta = { id: 'p 1', estado: 'Cancelada', pagado: false, avisoEnviado: true };
    const f = simular(respuesta);
    const resultado = await cancelarPedido('tok', 'r', 's', 'p 1', { motivo: 'Otro', detalle: 'Cliente se fue' });
    expect(resultado).toEqual(respuesta);
    verificar(f, '/api/r/r/s/s/tablero/pedidos/p%201/cancelacion', 'POST');
    const [, init] = f.mock.calls[0] as [string, RequestInit];
    expect(new Headers(init.headers).get('Content-Type')).toBe('application/json');
    expect(JSON.parse(init.body as string)).toEqual({ motivo: 'Otro', detalle: 'Cliente se fue' });
  });

  it('030/RF-11: reimprimir hace POST a …/tablero/pedidos/{id}/reimpresion con { estacion }', async () => {
    const respuesta = { trabajoId: 't1', pedidoId: 'p 1', estacion: 'Cocina' };
    const f = simular(respuesta);
    expect(await reimprimir('tok', 'r', 's', 'p 1', 'Cocina')).toEqual(respuesta);
    verificar(f, '/api/r/r/s/s/tablero/pedidos/p%201/reimpresion', 'POST');
    const [, init] = f.mock.calls[0] as [string, RequestInit];
    expect(new Headers(init.headers).get('Content-Type')).toBe('application/json');
    expect(JSON.parse(init.body as string)).toEqual({ estacion: 'Cocina' });
  });

  it('017/RF-01: claveTablero identifica vista, restaurante y sucursal', () => {
    expect(claveTablero('cocina', 'r', 's')).toEqual(['tablero', 'cocina', 'r', 's']);
  });
});
