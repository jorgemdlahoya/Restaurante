import { test, expect, type APIRequestContext, type Page } from '@playwright/test';
import {
  confirmarPedidoConCodigo,
  crearCategoria,
  crearPlatillo,
  crearRestauranteConSucursalAbierta,
  enviarPedido,
  fila,
} from './arranquePedido';

// Flujo real de la feature 021 contra el sistema levantado: el administrador registra dos impresoras desde la
// pantalla `Impresoras` y copia sus códigos de vinculación; el cliente confirma un pedido web; el teléfono (simulado
// con `request` y la cabecera `X-Codigo-Dispositivo`) ve los trabajos, reclama el de Cocina, otro teléfono recibe 409 y
// el primero informa "impreso". Necesita la API con WHATSAPP_MODO_PRUEBAS=true (el código de confirmación se muestra
// en la página). Las pruebas comparten el estado y se ejecutan en orden.

const apiUrl = process.env.E2E_API_URL ?? 'http://localhost:5000';
const AVISO_CODIGO = 'Cópialo ahora en la app de impresión: no se volverá a mostrar.';
const FORMATO_CODIGO = /^[A-Za-z0-9_-]{43}$/;

type Trabajo = { id: string; pedidoId: string; numeroOrden: number; estacion: string; estado: string; intentos: number };

test.describe.configure({ mode: 'serial' });

test.describe('021: cola de impresión', () => {
  let page: Page;
  let slug: string;
  let codigoCocina: string;
  let codigoBarra: string;
  let trabajoCocina: Trabajo;

  const rutaTrabajos = () => `${apiUrl}/api/r/${slug}/s/centro/impresion/trabajos`;
  const telefono = (codigo: string) => ({ 'X-Codigo-Dispositivo': codigo });

  async function listar(request: APIRequestContext, codigo: string): Promise<Trabajo[]> {
    const respuesta = await request.get(rutaTrabajos(), { headers: telefono(codigo) });
    expect(respuesta.status()).toBe(200);
    return (await respuesta.json()) as Trabajo[];
  }

  /** Registra la impresora desde la pantalla, lee su código del diálogo y lo cierra con `Listo`. */
  async function registrarImpresora(nombre: string): Promise<string> {
    await page.getByRole('button', { name: 'Agregar impresora' }).click();
    await expect(page.getByRole('radio', { name: '58 mm' })).toBeChecked();
    await expect(page.getByRole('checkbox', { name: 'Mostrador' })).toBeChecked();
    await expect(page.getByRole('checkbox', { name: 'Cocina' })).toBeChecked();
    await page.getByLabel('Nombre').fill(nombre);
    await page.getByRole('button', { name: 'Guardar' }).click();

    const dialogo = page.getByRole('dialog', { name: 'Código de vinculación' });
    await expect(dialogo).toBeVisible();
    await expect(dialogo).toContainText(AVISO_CODIGO);
    const codigo = ((await dialogo.locator('code').textContent()) ?? '').trim();
    if (!FORMATO_CODIGO.test(codigo)) throw new Error('El diálogo no muestra un código de vinculación de 43 caracteres');
    await dialogo.getByRole('button', { name: 'Listo' }).click();
    await expect(dialogo).toHaveCount(0);
    return codigo;
  }

  test.beforeAll(async ({ browser }) => {
    page = await browser.newPage();
    ({ slug } = await crearRestauranteConSucursalAbierta(page, 'e2e-impr'));
    await page.goto(`/r/${slug}/menu/categorias`);
    await crearCategoria(page, 'Bebidas', '1');
    await fila(page, 'Bebidas').getByRole('link', { name: 'Platillos' }).click();
    await crearPlatillo(page, 'Agua de jamaica', '33.33');
  });

  test.afterAll(async () => {
    await page.context().close();
  });

  test('021/RF-02: el administrador registra una impresora con ambas estaciones y obtiene su código en la pantalla', async () => {
    await page.goto(`/r/${slug}/impresoras`);
    await expect(page.getByRole('heading', { level: 1, name: 'Impresoras' })).toBeVisible();

    codigoCocina = await registrarImpresora('Teléfono cocina');
    const filaImpresora = page.getByRole('listitem', { name: 'Teléfono cocina', exact: true });
    await expect(filaImpresora).toContainText('58 mm');
    await expect(filaImpresora).toContainText('Mostrador');
    await expect(filaImpresora).toContainText('Cocina');
    // El código se muestra una sola vez: ya no está en la pantalla.
    await expect(page.getByText(codigoCocina)).toHaveCount(0);

    codigoBarra = await registrarImpresora('Teléfono barra');
    expect(codigoBarra).not.toBe(codigoCocina);
  });

  test('021/RF-10: al confirmar un pedido web el teléfono ve dos trabajos Pendiente con el número de la orden', async ({
    browser,
    request,
  }) => {
    expect(await listar(request, codigoCocina)).toEqual([]);

    const contexto = await browser.newContext();
    try {
      const cliente = await contexto.newPage();
      await cliente.goto(`/r/${slug}/s/centro`);
      await cliente.getByRole('button', { name: 'Agregar uno de Agua de jamaica' }).click();
      await cliente.getByRole('button', { name: 'Continuar' }).click();
      await expect(cliente.getByRole('heading', { level: 1, name: 'Tu pedido' })).toBeVisible();
      await enviarPedido(cliente, 'José Ñúñez', '55 1234 5678');
      await expect(cliente.getByRole('heading', { level: 1, name: 'Pedido #1 registrado' })).toBeVisible();
      await confirmarPedidoConCodigo(cliente, 1);
    } finally {
      await contexto.close();
    }

    const trabajos = await listar(request, codigoCocina);
    expect(trabajos).toHaveLength(2);
    expect(trabajos.map((t) => t.estacion).sort()).toEqual(['Cocina', 'Mostrador']);
    for (const trabajo of trabajos) {
      expect(trabajo).toMatchObject({ numeroOrden: 1, estado: 'Pendiente', intentos: 0 });
    }
    trabajoCocina = trabajos.find((t) => t.estacion === 'Cocina')!;
    // La otra impresora (misma sucursal y estaciones) ve la misma cola.
    expect(await listar(request, codigoBarra)).toHaveLength(2);
  });

  test('021/RF-15: el teléfono reclama el trabajo de Cocina', async ({ request }) => {
    const respuesta = await request.post(`${rutaTrabajos()}/${trabajoCocina.id}/reclamo`, {
      headers: telefono(codigoCocina),
    });
    expect(respuesta.status()).toBe(200);
    expect(await respuesta.json()).toMatchObject({
      id: trabajoCocina.id,
      estacion: 'Cocina',
      estado: 'Enviado',
      intentos: 1,
    });
  });

  test('021/RF-16: una segunda impresora con otro código recibe 409 al reclamarlo', async ({ request }) => {
    const respuesta = await request.post(`${rutaTrabajos()}/${trabajoCocina.id}/reclamo`, {
      headers: telefono(codigoBarra),
    });
    expect(respuesta.status()).toBe(409);
    expect(await respuesta.json()).toMatchObject({ detail: 'El trabajo ya lo tomó otro dispositivo.' });
    // Reclamado y vigente: ya no aparece en la cola de la otra impresora.
    expect((await listar(request, codigoBarra)).map((t) => t.id)).not.toContain(trabajoCocina.id);
  });

  test('021/RF-17: el teléfono informa "impreso" y el trabajo ya no aparece en la cola', async ({ request }) => {
    const respuesta = await request.post(`${rutaTrabajos()}/${trabajoCocina.id}/resultado`, {
      headers: telefono(codigoCocina),
      data: { impreso: true },
    });
    expect(respuesta.status()).toBe(200);
    expect(await respuesta.json()).toMatchObject({ id: trabajoCocina.id, estado: 'Impreso' });

    for (const codigo of [codigoCocina, codigoBarra]) {
      const cola = await listar(request, codigo);
      expect(cola.map((t) => t.id)).not.toContain(trabajoCocina.id);
      expect(cola.map((t) => t.estacion)).toEqual(['Mostrador']);
    }
  });
});
