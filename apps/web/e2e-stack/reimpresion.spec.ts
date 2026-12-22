import { test, expect, type APIRequestContext, type Page } from '@playwright/test';
import {
  confirmarPedidoConCodigo,
  crearCategoria,
  crearPlatillo,
  crearRestauranteConSucursalAbierta,
  enviarPedido,
  fila,
} from './arranquePedido';

// Flujo real de la feature 030 contra el sistema levantado: con un restaurante nuevo, una impresora de 58 mm de Cocina
// y un pedido web confirmado, el teléfono (simulado con `request` y la cabecera `X-Codigo-Dispositivo`) imprime el
// original y un cajero reimprime el ticket desde Caja. Necesita la API con WHATSAPP_MODO_PRUEBAS=true. Las pruebas
// comparten el estado y van en orden.
//
// El ticket está en CP858, que coincide con ASCII en 0x20-0x7E: basta con buscar textos ASCII en los bytes.

const apiUrl = process.env.E2E_API_URL ?? 'http://localhost:5000';
const AVISO_ENVIADA = 'Reimpresión enviada a Cocina';
const ERROR_ESPERANDO = 'Ya hay un ticket de Cocina esperando impresión';

type Trabajo = { id: string; pedidoId: string; numeroOrden: number; estacion: string; estado: string };

test.describe.configure({ mode: 'serial' });

test.describe('030: reimpresión de tickets', () => {
  let admin: Page;
  let caja: Page;
  let slug: string;
  let codigo: string;

  const rutaTrabajos = () => `${apiUrl}/api/r/${slug}/s/centro/impresion/trabajos`;
  const telefono = () => ({ 'X-Codigo-Dispositivo': codigo });
  const tarjeta = () => caja.getByRole('article', { name: 'Pedido #1', exact: true });

  async function listar(request: APIRequestContext): Promise<Trabajo[]> {
    const respuesta = await request.get(rutaTrabajos(), { headers: telefono() });
    expect(respuesta.status()).toBe(200);
    return (await respuesta.json()) as Trabajo[];
  }

  /** El teléfono reclama el trabajo, informa que se imprimió y devuelve el ticket decodificado (un carácter por byte). */
  async function imprimir(request: APIRequestContext, trabajo: Trabajo) {
    const reclamo = await request.post(`${rutaTrabajos()}/${trabajo.id}/reclamo`, { headers: telefono() });
    expect(reclamo.status()).toBe(200);
    const { ticket } = (await reclamo.json()) as { ticket: string };
    const resultado = await request.post(`${rutaTrabajos()}/${trabajo.id}/resultado`, {
      headers: telefono(),
      data: { impreso: true },
    });
    expect(resultado.status()).toBe(200);
    return Buffer.from(ticket, 'base64').toString('latin1');
  }

  /** En la tarjeta de Caja, «Reimprimir» → «Cocina»; devuelve el estado HTTP que respondió la API. */
  async function reimprimirCocina() {
    const respuesta = caja.waitForResponse((r) => r.request().method() === 'POST' && r.url().endsWith('/reimpresion'));
    await tarjeta().getByRole('button', { name: 'Reimprimir' }).click();
    await caja.getByRole('dialog', { name: '¿Qué ticket reimprimir?' }).getByRole('button', { name: 'Cocina' }).click();
    return (await respuesta).status();
  }

  test.beforeAll(async ({ browser }) => {
    test.setTimeout(60_000);
    admin = await browser.newPage();
    ({ slug } = await crearRestauranteConSucursalAbierta(admin, 'e2e-reimp'));
    await admin.goto(`/r/${slug}/menu/categorias`);
    await crearCategoria(admin, 'Bebidas', '1');
    await fila(admin, 'Bebidas').getByRole('link', { name: 'Platillos' }).click();
    await crearPlatillo(admin, 'Agua de jamaica', '33.33');

    // La sesión del administrador (sessionStorage) da el token para registrar la impresora.
    const token = await admin.evaluate(
      () => (JSON.parse(sessionStorage.getItem('restaurante.sesion') ?? '{}') as { token?: string }).token ?? '',
    );
    expect(token).not.toBe('');
    const alta = await admin.request.post(`${apiUrl}/api/r/${slug}/s/centro/impresoras`, {
      headers: { Authorization: `Bearer ${token}` },
      data: { nombre: 'Teléfono cocina', ancho: 58, estaciones: ['Cocina'] },
    });
    expect(alta.status()).toBe(201);
    codigo = ((await alta.json()) as { codigoVinculacion: string }).codigoVinculacion;

    // El administrador crea el cajero de Centro.
    const marca = Date.now();
    const cajero = { usuario: `cajero.${marca}`, clave: `Cajero-${marca}` };
    await admin.goto(`/r/${slug}/usuarios`);
    await admin.getByRole('button', { name: 'Nuevo usuario' }).click();
    const formulario = admin.getByRole('form', { name: 'Nuevo usuario' });
    await formulario.getByLabel('Usuario', { exact: true }).fill(cajero.usuario);
    await formulario.getByLabel('Contraseña', { exact: true }).fill(cajero.clave);
    await formulario.getByLabel('Rol').selectOption({ label: 'Cajero' });
    await formulario.getByRole('group', { name: 'Sucursales' }).getByLabel('Centro').check();
    await formulario.getByRole('button', { name: 'Guardar' }).click();
    await expect(formulario).toBeHidden();

    // El cajero entra en su propio navegador (contexto sin la sesión del administrador).
    caja = await (await browser.newContext()).newPage();
    await caja.goto(`/r/${slug}/login`);
    await caja.getByLabel('Usuario', { exact: true }).fill(cajero.usuario);
    await caja.getByLabel('Contraseña', { exact: true }).fill(cajero.clave);
    await caja.getByRole('button', { name: 'Iniciar sesión' }).click();
    await expect(caja).toHaveURL(new RegExp(`/r/${slug}/inicio$`));

    // El cliente (contexto sin sesión) pide un agua y confirma el pedido.
    const contexto = await browser.newContext();
    try {
      const cliente = await contexto.newPage();
      await cliente.goto(`/r/${slug}/s/centro`);
      await cliente.getByRole('button', { name: 'Agregar uno de Agua de jamaica' }).click();
      await cliente.getByRole('button', { name: 'Continuar' }).click();
      await expect(cliente.getByRole('heading', { level: 1, name: 'Tu pedido' })).toBeVisible();
      await enviarPedido(cliente, 'Ana Lopez', '55 1234 5678');
      await expect(cliente.getByRole('heading', { level: 1, name: 'Pedido #1 registrado' })).toBeVisible();
      await confirmarPedidoConCodigo(cliente, 1);
    } finally {
      await contexto.close();
    }
  });

  test.afterAll(async () => {
    await caja?.context().close();
    await admin?.context().close();
  });

  test('030/RF-18: tras imprimir el original, Caja reimprime Cocina y el teléfono reclama un ticket que contiene REIMPRESI', async ({
    request,
  }) => {
    const [original] = await listar(request);
    expect(original).toMatchObject({ numeroOrden: 1, estacion: 'Cocina' });
    expect(await imprimir(request, original)).not.toContain('REIMPRESI');
    expect(await listar(request)).toEqual([]);

    await caja.goto(`/r/${slug}/tablero/caja`);
    await expect(caja.getByRole('heading', { level: 1, name: 'Caja' })).toBeVisible();
    expect(await reimprimirCocina()).toBe(200);
    await expect(tarjeta().getByRole('status').filter({ hasText: AVISO_ENVIADA })).toBeVisible();

    const cola = await listar(request);
    expect(cola).toHaveLength(1);
    expect(cola[0]).toMatchObject({ pedidoId: original.pedidoId, estacion: 'Cocina' });
    expect(cola[0].id).not.toBe(original.id);

    const ticket = await imprimir(request, cola[0]);
    expect(ticket).toContain('REIMPRESI');
    expect(ticket).toContain('ORDEN #1');
  });

  test('030/RF-05: pedir otra reimpresión de Cocina antes de reclamarla muestra «Ya hay un ticket de Cocina esperando impresión»', async ({
    request,
  }) => {
    // La reimpresión de la prueba anterior ya se imprimió: ésta se acepta y queda esperando.
    expect(await reimprimirCocina()).toBe(200);
    expect(await reimprimirCocina()).toBe(409);
    await expect(tarjeta().getByRole('alert')).toHaveText(ERROR_ESPERANDO);
    expect(await listar(request)).toHaveLength(1);
  });
});
