import { test, expect, type APIRequestContext, type Browser, type Page } from '@playwright/test';
import {
  confirmarPedidoConCodigo,
  crearCategoria,
  crearPlatillo,
  crearRestauranteConSucursalAbierta,
  enviarPedido,
  fila,
} from './arranquePedido';

// Flujo real de la feature 022 contra el sistema levantado: con un restaurante nuevo, una impresora de 58 mm con ambas
// estaciones y dos pedidos web confirmados, el teléfono (simulado con `request` y la cabecera `X-Codigo-Dispositivo`)
// reclama los trabajos del primero y recibe el ticket ESC/POS en base64; el segundo se cancela en caja antes de
// imprimir. Necesita la API con WHATSAPP_MODO_PRUEBAS=true. Las pruebas comparten el estado y van en orden.
//
// El ticket está en CP858, que coincide con ASCII en 0x20-0x7E: basta con buscar textos ASCII en los bytes (los de
// control ESC/POS quedan como caracteres no imprimibles) y usar un cliente sin acentos.

const apiUrl = process.env.E2E_API_URL ?? 'http://localhost:5000';
const CLIENTE = 'Ana Lopez';
const MENSAJE_CANCELADO = 'El pedido de este trabajo fue cancelado.';

type Trabajo = { id: string; pedidoId: string; numeroOrden: number; estacion: string; estado: string; intentos: number };

/** El cliente (contexto sin sesión) pide un agua, envía el pedido y lo confirma con el código del modo de pruebas. */
async function pedirYConfirmar(browser: Browser, slug: string, numero: number, nombre: string, whatsApp: string) {
  const contexto = await browser.newContext();
  try {
    const cliente = await contexto.newPage();
    await cliente.goto(`/r/${slug}/s/centro`);
    await cliente.getByRole('button', { name: 'Agregar uno de Agua de jamaica' }).click();
    await cliente.getByRole('button', { name: 'Continuar' }).click();
    await expect(cliente.getByRole('heading', { level: 1, name: 'Tu pedido' })).toBeVisible();
    await enviarPedido(cliente, nombre, whatsApp);
    await expect(cliente.getByRole('heading', { level: 1, name: `Pedido #${numero} registrado` })).toBeVisible();
    await confirmarPedidoConCodigo(cliente, numero);
  } finally {
    await contexto.close();
  }
}

test.describe.configure({ mode: 'serial' });

test.describe('022: ticket de impresión', () => {
  let page: Page;
  let slug: string;
  let token: string;
  let codigo: string;
  let trabajosPedido1: Trabajo[];
  let trabajosPedido2: Trabajo[];

  const rutaTrabajos = () => `${apiUrl}/api/r/${slug}/s/centro/impresion/trabajos`;
  const telefono = () => ({ 'X-Codigo-Dispositivo': codigo });

  async function listar(request: APIRequestContext): Promise<Trabajo[]> {
    const respuesta = await request.get(rutaTrabajos(), { headers: telefono() });
    expect(respuesta.status()).toBe(200);
    return (await respuesta.json()) as Trabajo[];
  }

  /** Reclama el trabajo y devuelve el ticket decodificado: un carácter por byte (latin1), sin interpretar CP858. */
  async function reclamarTicket(request: APIRequestContext, trabajo: Trabajo) {
    const respuesta = await request.post(`${rutaTrabajos()}/${trabajo.id}/reclamo`, { headers: telefono() });
    expect(respuesta.status()).toBe(200);
    const cuerpo = (await respuesta.json()) as Trabajo & { ticket: string };
    expect(cuerpo).toMatchObject({ id: trabajo.id, estacion: trabajo.estacion, estado: 'Enviado' });
    const bytes = Buffer.from(cuerpo.ticket, 'base64');
    // Inicio `ESC @` + `ESC t 19` (CP858) y final `GS V B 3` (corte).
    expect([...bytes.subarray(0, 5)]).toEqual([0x1b, 0x40, 0x1b, 0x74, 0x13]);
    expect([...bytes.subarray(bytes.length - 4)]).toEqual([0x1d, 0x56, 0x42, 0x03]);
    return bytes.toString('latin1');
  }

  test.beforeAll(async ({ browser }) => {
    page = await browser.newPage();
    ({ slug } = await crearRestauranteConSucursalAbierta(page, 'e2e-tkt'));
    await page.goto(`/r/${slug}/menu/categorias`);
    await crearCategoria(page, 'Bebidas', '1');
    await fila(page, 'Bebidas').getByRole('link', { name: 'Platillos' }).click();
    await crearPlatillo(page, 'Agua de jamaica', '33.33');

    // La sesión del administrador (sessionStorage) da el token para registrar la impresora y cancelar en caja.
    token = await page.evaluate(
      () => (JSON.parse(sessionStorage.getItem('restaurante.sesion') ?? '{}') as { token?: string }).token ?? '',
    );
    expect(token).not.toBe('');
    const alta = await page.request.post(`${apiUrl}/api/r/${slug}/s/centro/impresoras`, {
      headers: { Authorization: `Bearer ${token}` },
      data: { nombre: 'Teléfono ticket', ancho: 58, estaciones: ['Mostrador', 'Cocina'] },
    });
    expect(alta.status()).toBe(201);
    codigo = ((await alta.json()) as { codigoVinculacion: string }).codigoVinculacion;
  });

  test.afterAll(async () => {
    await page.context().close();
  });

  test('022/RF-01: el teléfono reclama el trabajo de Mostrador y el ticket decodificado contiene ORDEN #, el nombre del cliente, TOTAL e IVA incluido', async ({
    browser,
    request,
  }) => {
    await pedirYConfirmar(browser, slug, 1, CLIENTE, '55 1234 5678');
    trabajosPedido1 = (await listar(request)).filter((t) => t.numeroOrden === 1);
    expect(trabajosPedido1.map((t) => t.estacion).sort()).toEqual(['Cocina', 'Mostrador']);

    const mostrador = trabajosPedido1.find((t) => t.estacion === 'Mostrador')!;
    const ticket = await reclamarTicket(request, mostrador);
    expect(ticket).toContain('MOSTRADOR');
    expect(ticket).toContain('ORDEN #1');
    expect(ticket).toContain(`Cliente: ${CLIENTE}`);
    expect(ticket).toContain('Agua de jamaica');
    expect(ticket).toContain('TOTAL');
    expect(ticket).toContain('$33.33');
    expect(ticket).toContain('IVA incluido: $4.60');
  });

  test('022/RF-08: el ticket de Cocina decodificado no contiene "$"', async ({ request }) => {
    const cocina = trabajosPedido1.find((t) => t.estacion === 'Cocina')!;
    const ticket = await reclamarTicket(request, cocina);
    expect(ticket).toContain('COCINA');
    expect(ticket).toContain('ORDEN #1');
    expect(ticket).toContain('Agua de jamaica');
    expect(ticket).not.toContain('$');
    expect(ticket).not.toContain('TOTAL');
  });

  test('022/RF-11: al cancelar en caja otro pedido antes de imprimir, sus trabajos desaparecen de la cola', async ({
    browser,
    request,
  }) => {
    await pedirYConfirmar(browser, slug, 2, 'Beto Ramos', '55 8765 4321');
    trabajosPedido2 = (await listar(request)).filter((t) => t.numeroOrden === 2);
    expect(trabajosPedido2.map((t) => t.estacion).sort()).toEqual(['Cocina', 'Mostrador']);

    const cancelacion = await request.post(`${apiUrl}/api/r/${slug}/s/centro/tablero/pedidos/${trabajosPedido2[0].pedidoId}/cancelacion`, {
      headers: { Authorization: `Bearer ${token}` },
      data: { motivo: 'IngredienteAgotado', detalle: null },
    });
    expect(cancelacion.status()).toBe(200);

    const cola = await listar(request);
    expect(cola.filter((t) => t.numeroOrden === 2)).toEqual([]);
  });

  test('022/RF-12: reclamar un trabajo de ese pedido cancelado responde 409 con el detalle exacto', async ({ request }) => {
    for (const trabajo of trabajosPedido2) {
      const respuesta = await request.post(`${rutaTrabajos()}/${trabajo.id}/reclamo`, { headers: telefono() });
      expect(respuesta.status()).toBe(409);
      const problema = (await respuesta.json()) as { detail: string; ticket?: string };
      expect(problema.detail).toBe(MENSAJE_CANCELADO);
      expect(problema.ticket).toBeUndefined();
    }
    expect((await listar(request)).filter((t) => t.numeroOrden === 2)).toEqual([]);
  });
});
