import { expect, test, type Page } from '@playwright/test';
import { abrirMenu } from './navegacion';
import { simularIdentidad, simularLoginRestaurante } from './apiSimulada';
import { pedidoCaja, simularTableroCaja, type PedidoTableroSimulado } from './apiSimuladaTablero';
import { simularHub } from './hubSimulado';
import { simularSucursales, sucursal } from './apiSimuladaSucursales';
import { simularMiSesion } from './apiSimuladaUsuarios';

const LA_ESQUINA = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };
const CENTRO = { slug: 'centro', nombre: 'Centro' };
const ZONA = 'America/Mexico_City';

function haceMinutos(minutos: number) {
  return new Date(Date.now() - minutos * 60_000 - 20_000).toISOString();
}

function horaEnZona(iso: string) {
  return new Intl.DateTimeFormat('es-MX', { timeZone: ZONA, hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }).format(
    new Date(iso),
  );
}

function pedido(page: Page, numero: number) {
  return page.getByRole('article', { name: `Pedido #${numero}`, exact: true });
}

async function entrar(page: Page, rol: string) {
  await simularIdentidad(page, LA_ESQUINA);
  await simularLoginRestaurante(page, 'la-esquina', { nombreUsuario: 'ana', contrasena: 'Clave-123', rol });
  await simularMiSesion(page, 'la-esquina', { nombreUsuario: 'ana', rol, sucursales: [CENTRO] });
  await simularSucursales(page, 'la-esquina', [sucursal({ id: 's1', nombre: 'Centro', slug: 'centro' })]);
  await page.goto('/r/la-esquina/login');
  await page.getByLabel('Usuario').fill('ana');
  await page.getByLabel('Contraseña').fill('Clave-123');
  await page.getByRole('button', { name: 'Iniciar sesión' }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/inicio$/);
}

async function abrirCaja(
  page: Page,
  pedidos: PedidoTableroSimulado[],
  acciones = [] as { status: number; title: string; detail: string }[],
) {
  const api = await simularTableroCaja(page, 'la-esquina', 'centro', { pedidos, acciones, zonaHoraria: ZONA });
  const hub = await simularHub(page, 'la-esquina', 'centro');
  await entrar(page, 'cajero');
  await page.goto('/r/la-esquina/tablero/caja');
  await expect(page.getByRole('heading', { level: 1, name: 'Caja' })).toBeVisible();
  return { api, hub };
}

const posts = (peticiones: { metodo: string; ruta: string }[]) => peticiones.filter((p) => p.metodo === 'POST');

test('017/RF-12: la vista Caja muestra número, hora, canal, cliente, teléfono, total, estado y Por cobrar/Pagado', async ({ page }) => {
  const creado41 = haceMinutos(20);
  await abrirCaja(page, [
    pedidoCaja({
      id: 'p41',
      numero: 41,
      canal: 'WhatsAppBot',
      estado: 'ListaParaEntrega',
      creadoEn: creado41,
      nombreCliente: 'Lucía Pérez',
      telefonoCliente: '5512345678',
      total: 1234.5,
    }),
    pedidoCaja({ id: 'p42', numero: 42, canal: 'Web', estado: 'Confirmada', creadoEn: haceMinutos(5), pagado: true, pagadoEn: haceMinutos(4) }),
  ]);

  const p41 = pedido(page, 41);
  await expect(p41).toContainText('#41');
  await expect(p41).toContainText(horaEnZona(creado41));
  await expect(p41).toContainText('WhatsApp');
  await expect(p41).toContainText('Lucía Pérez');
  await expect(p41).toContainText('5512345678');
  await expect(p41).toContainText('$1,234.50');
  await expect(p41).toContainText('Lista para entregar');
  await expect(p41).toContainText('Por cobrar');
  await expect(p41.getByRole('button', { name: 'Pagado' })).toBeVisible();

  const p42 = pedido(page, 42);
  await expect(p42).toContainText('Web');
  await expect(p42).toContainText('Nuevo');
  await expect(p42).toContainText('Pagado');
  await expect(p42).not.toContainText('Por cobrar');
  await expect(p42.getByRole('button', { name: 'Pagado' })).toHaveCount(0);

  await expect(page.getByRole('article').first()).toHaveAccessibleName('Pedido #41');
});

test('017/RF-12: sin pedidos muestra No hay pedidos activos', async ({ page }) => {
  await abrirCaja(page, []);

  await expect(page.getByText('No hay pedidos activos')).toBeVisible();
  await expect(page.getByRole('article')).toHaveCount(0);
});

test('017/RF-16: Pagado pide confirmación; Cancelar no envía nada y Sí, cobrado marca Pagado y quita el botón', async ({ page }) => {
  const { api } = await abrirCaja(page, [pedidoCaja({ id: 'p41', numero: 41, total: 150, creadoEn: haceMinutos(5) })]);

  await pedido(page, 41).getByRole('button', { name: 'Pagado' }).click();
  const dialogo = page.getByRole('dialog');
  await expect(dialogo).toContainText('¿Confirmas que cobraste el pedido #41 por $150.00?');
  await dialogo.getByRole('button', { name: 'Cancelar' }).click();

  await expect(page.getByRole('dialog')).toHaveCount(0);
  expect(posts(api.peticiones)).toEqual([]);

  await pedido(page, 41).getByRole('button', { name: 'Pagado' }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Sí, cobrado' }).click();

  await expect(page.getByRole('dialog')).toHaveCount(0);
  await expect(pedido(page, 41).getByRole('button', { name: 'Pagado' })).toHaveCount(0);
  await expect(pedido(page, 41)).toContainText('Pagado');
  await expect(pedido(page, 41)).not.toContainText('Por cobrar');
  expect(posts(api.peticiones)).toEqual([{ metodo: 'POST', ruta: 'p41/pago' }]);
});

test('017/RF-17: Entregada está deshabilitado con Cobra antes de entregar en un pedido lista sin cobrar', async ({ page }) => {
  await abrirCaja(page, [pedidoCaja({ id: 'p41', numero: 41, estado: 'ListaParaEntrega', creadoEn: haceMinutos(5) })]);

  await expect(pedido(page, 41).getByRole('button', { name: 'Entregada' })).toBeDisabled();
  await expect(pedido(page, 41)).toContainText('Cobra antes de entregar');
});

test('017/RF-17: en un pedido lista y pagado Entregada lo saca de la vista', async ({ page }) => {
  const { api } = await abrirCaja(page, [
    pedidoCaja({ id: 'p41', numero: 41, estado: 'ListaParaEntrega', pagado: true, pagadoEn: haceMinutos(2), creadoEn: haceMinutos(5) }),
  ]);

  await pedido(page, 41).getByRole('button', { name: 'Entregada' }).click();

  await expect(pedido(page, 41)).toHaveCount(0);
  await expect(page.getByText('No hay pedidos activos')).toBeVisible();
  expect(posts(api.peticiones)).toEqual([{ metodo: 'POST', ruta: 'p41/entrega' }]);
});

test('017/RF-17: un error del servidor se muestra en el pedido y recarga el tablero', async ({ page }) => {
  const { api } = await abrirCaja(
    page,
    [pedidoCaja({ id: 'p41', numero: 41, estado: 'ListaParaEntrega', pagado: true, pagadoEn: haceMinutos(2), creadoEn: haceMinutos(5) })],
    [{ status: 400, title: 'Solicitud inválida', detail: 'Cobra el pedido antes de entregarlo' }],
  );
  await expect(pedido(page, 41)).toBeVisible();
  const lecturasAntes = api.peticiones.filter((p) => p.ruta === 'caja').length;

  await pedido(page, 41).getByRole('button', { name: 'Entregada' }).click();

  await expect(pedido(page, 41)).toContainText('Cobra el pedido antes de entregarlo');
  await expect.poll(() => api.peticiones.filter((p) => p.ruta === 'caja').length).toBeGreaterThan(lecturasAntes);
});

test('017/RF-21: un aviso actualizado refleja el nuevo estado sin recargar', async ({ page }) => {
  const { api, hub } = await abrirCaja(page, [pedidoCaja({ id: 'p41', numero: 41, estado: 'Confirmada', creadoEn: haceMinutos(5) })]);
  await expect(pedido(page, 41)).toContainText('Nuevo');

  api.actualizar('p41', { estado: 'ListaParaEntrega' });
  await hub.emitir('p41', 'actualizado');

  await expect(pedido(page, 41)).toContainText('Lista para entregar');
});

test('017/RF-22: con el sonido activado un aviso nuevo reproduce la alerta', async ({ page }) => {
  // Espía del AudioContext: cuenta los osciladores creados.
  await page.addInitScript(() => {
    const w = window as unknown as { __tonos: number; AudioContext: unknown };
    w.__tonos = 0;
    class AudioContextEspia {
      state = 'running';
      currentTime = 0;
      destination = {};
      resume() {
        return Promise.resolve();
      }
      createOscillator() {
        w.__tonos += 1;
        return { type: 'sine', frequency: { value: 0 }, connect() {}, start() {}, stop() {} };
      }
      createGain() {
        return { gain: { setValueAtTime() {}, exponentialRampToValueAtTime() {} }, connect() {} };
      }
    }
    w.AudioContext = AudioContextEspia;
  });
  const { api, hub } = await abrirCaja(page, []);
  const tonos = () => page.evaluate(() => (window as unknown as { __tonos: number }).__tonos);

  api.agregar(pedidoCaja({ id: 'p50', numero: 50, creadoEn: haceMinutos(0) }));
  await hub.emitir('p50', 'nuevo');
  await expect(pedido(page, 50)).toBeVisible();
  expect(await tonos()).toBe(0);

  await page.getByRole('button', { name: 'Activar sonido' }).click();
  api.agregar(pedidoCaja({ id: 'p51', numero: 51, creadoEn: haceMinutos(0) }));
  await hub.emitir('p51', 'nuevo');

  await expect(pedido(page, 51)).toBeVisible();
  await expect.poll(tonos).toBeGreaterThan(0);
});

test('017/RF-23: el inicio muestra Caja al cajero y no al cocinero; el administrador ve las dos', async ({ page, context }) => {
  await simularTableroCaja(page, 'la-esquina', 'centro', { pedidos: [], zonaHoraria: ZONA });
  await simularHub(page, 'la-esquina', 'centro');
  await entrar(page, 'cajero');

  const menu = await abrirMenu(page);
  await expect(menu.getByRole('link', { name: 'Cocina', exact: true })).toHaveCount(0);
  await menu.getByRole('link', { name: 'Caja', exact: true }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/tablero\/caja$/);
  await expect(page.getByRole('heading', { level: 1, name: 'Caja' })).toBeVisible();

  const cocinero = await context.newPage();
  await entrar(cocinero, 'cocinero');
  const menuCocinero = await abrirMenu(cocinero);
  await expect(menuCocinero.getByRole('link', { name: 'Cocina', exact: true })).toBeVisible();
  await expect(menuCocinero.getByRole('link', { name: 'Caja', exact: true })).toHaveCount(0);

  const admin = await context.newPage();
  await entrar(admin, 'administrador_general');
  const menuAdmin = await abrirMenu(admin);
  await expect(menuAdmin.getByRole('link', { name: 'Cocina', exact: true })).toBeVisible();
  await expect(menuAdmin.getByRole('link', { name: 'Caja', exact: true })).toBeVisible();
});

test('017/RNF-04: a 768 px la vista Caja cabe sin desplazamiento horizontal', async ({ page }) => {
  await page.setViewportSize({ width: 768, height: 1024 });
  await abrirCaja(page, [
    pedidoCaja({
      id: 'p41',
      numero: 41,
      estado: 'ListaParaEntrega',
      nombreCliente: 'María Guadalupe Hernández de la Fuente y Villaseñor',
      total: 12345.5,
      creadoEn: haceMinutos(9),
    }),
    pedidoCaja({ id: 'p42', numero: 42, estado: 'ListaParaEntrega', pagado: true, pagadoEn: haceMinutos(1), creadoEn: haceMinutos(3) }),
  ]);
  await expect(pedido(page, 41)).toBeVisible();

  const desborda = await page.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth);
  expect(desborda).toBe(false);

  for (const boton of [
    pedido(page, 41).getByRole('button', { name: 'Pagado' }),
    pedido(page, 42).getByRole('button', { name: 'Entregada' }),
  ]) {
    const caja = await boton.boundingBox();
    expect(caja!.height).toBeGreaterThanOrEqual(44);
  }
});
