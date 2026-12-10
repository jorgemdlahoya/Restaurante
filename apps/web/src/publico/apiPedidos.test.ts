import { afterEach, describe, expect, it, vi } from 'vitest';
import { ErrorApi } from '../api/cliente';
import {
  ErrorCambiosPedido,
  cancelarPedido,
  confirmarPedido,
  intentosRestantes,
  obtenerPedido,
  registrarPedido,
  reenviarCodigo,
} from './apiPedidos';
import type { LineaPedido } from './carrito';

afterEach(() => vi.unstubAllGlobals());

const linea = (extra: Partial<LineaPedido> = {}): LineaPedido => ({
  varianteId: 'v1',
  opcionIds: ['o1'],
  cantidad: 2,
  clave: 'v1|o1',
  platilloId: 'p1',
  nombre: 'Taco',
  configuracion: 'Salsa',
  precioUnitarioCentavos: 13550,
  ...extra,
});

const datos = (lineas: LineaPedido[]) => ({
  nombre: 'Ana López',
  telefono: '55 1234 5678',
  consentimiento: true,
  claveIdempotencia: 'clave-1',
  lineas,
});

function respuesta(estado: number, cuerpo: unknown, tipo = 'application/json') {
  return new Response(JSON.stringify(cuerpo), { status: estado, headers: { 'Content-Type': tipo } });
}

describe('apiPedidos', () => {
  it('015/RF-14: registrarPedido envía las líneas con su precio unitario visto y sin token', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValue(respuesta(201, { id: 'x', numero: 7, estado: 'PendienteConfirmacion', total: 271 }));
    vi.stubGlobal('fetch', fetchMock);

    const pedido = await registrarPedido(
      'la esquina',
      'centro/1',
      datos([linea(), linea({ varianteId: 'v2', opcionIds: [], cantidad: 1, precioUnitarioCentavos: 3000 })]),
    );

    expect(pedido).toEqual({ id: 'x', numero: 7, estado: 'PendienteConfirmacion', total: 271 });
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe('/api/r/la%20esquina/s/centro%2F1/pedidos');
    expect(init.method).toBe('POST');
    const cabeceras = new Headers(init.headers);
    expect(cabeceras.get('Authorization')).toBeNull();
    expect(cabeceras.get('Content-Type')).toBe('application/json');
    expect(JSON.parse(init.body as string)).toEqual({
      nombre: 'Ana López',
      telefono: '55 1234 5678',
      consentimiento: true,
      claveIdempotencia: 'clave-1',
      totalVisto: 301,
      lineas: [
        { varianteId: 'v1', opcionIds: ['o1'], cantidad: 2, precioUnitario: 135.5 },
        { varianteId: 'v2', opcionIds: [], cantidad: 1, precioUnitario: 30 },
      ],
    });
  });

  it('015/RF-15: un 409 de cambios produce ErrorCambiosPedido', async () => {
    const cambios = [
      { indice: 0, tipo: 'precio', precioAnterior: 130, precioNuevo: 135 },
      { indice: 1, tipo: 'quitada' },
    ];
    vi.stubGlobal(
      'fetch',
      vi
        .fn()
        .mockResolvedValue(
          respuesta(409, { title: 'El pedido cambió', status: 409, cambios, total: 270 }, 'application/problem+json'),
        ),
    );

    const error = await registrarPedido('s', 'c', datos([linea()])).catch((e: unknown) => e);

    expect(error).toBeInstanceOf(ErrorCambiosPedido);
    expect((error as ErrorCambiosPedido).cambios).toEqual(cambios);
    expect((error as ErrorCambiosPedido).total).toBe(270);
  });

  it('015/RF-15: otros errores se propagan como ErrorApi', async () => {
    vi.stubGlobal(
      'fetch',
      vi
        .fn()
        .mockResolvedValue(
          respuesta(409, { title: 'Conflicto', detail: 'Estamos cerrados por el momento' }, 'application/problem+json'),
        ),
    );

    const error = await registrarPedido('s', 'c', datos([linea()])).catch((e: unknown) => e);

    expect(error).toBeInstanceOf(ErrorApi);
    expect(error).not.toBeInstanceOf(ErrorCambiosPedido);
    expect((error as ErrorApi).detalle).toBe('Estamos cerrados por el momento');
  });

  it('016/RF-15: obtenerPedido usa la ruta del pedido y no envía token', async () => {
    const cuerpo = {
      numero: 7,
      estado: 'PendienteConfirmacion',
      total: 271,
      telefonoTerminacion: '5678',
      verificacion: { venceEn: '2026-01-01T00:10:00Z', intentosRestantes: 3, reenviosRestantes: 3, ultimoEnvioFallido: false },
    };
    const fetchMock = vi.fn().mockResolvedValue(respuesta(200, cuerpo));
    vi.stubGlobal('fetch', fetchMock);

    const pedido = await obtenerPedido('la esquina', 'centro/1', 'id/1');

    expect(pedido).toEqual(cuerpo);
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe('/api/r/la%20esquina/s/centro%2F1/pedidos/id%2F1');
    expect(init.method ?? 'GET').toBe('GET');
    expect(new Headers(init.headers).get('Authorization')).toBeNull();
  });

  it('016/RF-17: confirmarPedido expone intentosRestantes del 400', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(respuesta(200, { numero: 7, estado: 'Confirmado' }))
      .mockResolvedValueOnce(
        respuesta(
          400,
          { title: 'Datos inválidos', errors: { codigo: ['Código incorrecto. Te quedan 2 intentos'] }, intentosRestantes: 2 },
          'application/problem+json',
        ),
      )
      .mockResolvedValueOnce(respuesta(404, { title: 'No encontrado', detail: 'Pedido no encontrado' }, 'application/problem+json'));
    vi.stubGlobal('fetch', fetchMock);

    expect(await confirmarPedido('s', 'c', 'id-1', '4821')).toEqual({ numero: 7, estado: 'Confirmado' });
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe('/api/r/s/s/c/pedidos/id-1/confirmacion');
    expect(init.method).toBe('POST');
    expect(new Headers(init.headers).get('Authorization')).toBeNull();
    expect(JSON.parse(init.body as string)).toEqual({ codigo: '4821' });

    const error = await confirmarPedido('s', 'c', 'id-1', '0000').catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ErrorApi);
    expect((error as ErrorApi).errores.codigo).toEqual(['Código incorrecto. Te quedan 2 intentos']);
    expect(intentosRestantes(error as ErrorApi)).toBe(2);

    const otro = await confirmarPedido('s', 'c', 'id-1', '0000').catch((e: unknown) => e);
    expect(intentosRestantes(otro as ErrorApi)).toBeNull();
  });

  it('018/RF-15: cancelarPedido del cliente hace POST a …/pedidos/{id}/cancelacion sin token y devuelve el pedido', async () => {
    const cuerpo = { numero: 7, estado: 'Cancelada', total: 271, telefonoTerminacion: '5678' };
    const fetchMock = vi.fn().mockResolvedValue(respuesta(200, cuerpo));
    vi.stubGlobal('fetch', fetchMock);

    const pedido = await cancelarPedido('la esquina', 'centro/1', 'id/1');

    expect(pedido).toEqual(cuerpo);
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe('/api/r/la%20esquina/s/centro%2F1/pedidos/id%2F1/cancelacion');
    expect(init.method).toBe('POST');
    expect(init.body).toBeUndefined();
    expect(new Headers(init.headers).get('Authorization')).toBeNull();
  });

  it('016/RF-17: reenviarCodigo devuelve codigoPrueba si viene', async () => {
    const cuerpo = { reenviosRestantes: 2, venceEn: '2026-01-01T00:10:00Z', codigoEnviado: true, codigoPrueba: '1234' };
    const fetchMock = vi.fn().mockResolvedValue(respuesta(200, cuerpo));
    vi.stubGlobal('fetch', fetchMock);

    const resultado = await reenviarCodigo('s', 'c/1', 'id-1');

    expect(resultado).toEqual(cuerpo);
    expect(resultado.codigoPrueba).toBe('1234');
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe('/api/r/s/s/c%2F1/pedidos/id-1/codigo');
    expect(init.method).toBe('POST');
    expect(init.body).toBeUndefined();
    expect(new Headers(init.headers).get('Authorization')).toBeNull();
  });
});
