import { expect, test, type Page } from '@playwright/test';
import { abrirMenu, abrirSeccion } from './navegacion';
import { simularIdentidad, simularLoginRestaurante } from './apiSimulada';
import { pedidoCocina, simularTableroCocina, type PedidoTableroSimulado } from './apiSimuladaTablero';
import { simularHub } from './hubSimulado';
import { simularSucursales, sucursal } from './apiSimuladaSucursales';
import { simularMiSesion } from './apiSimuladaUsuarios';

const LA_ESQUINA = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };
const CENTRO = { slug: 'centro', nombre: 'Centro' };
const NORTE = { slug: 'norte', nombre: 'Norte' };
const ZONA = 'America/Mexico_City';

/** Fecha de hace `minutos` minutos (con 20 s de margen para que "hace {n} min" sea estable). */
function haceMinutos(minutos: number) {
  return new Date(Date.now() - minutos * 60_000 - 20_000).toISOString();
}

function horaEnZona(iso: string) {
  return new Intl.DateTimeFormat('es-MX', { timeZone: ZONA, hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }).format(
    new Date(iso),
  );
}

function tarjeta(page: Page, numero: number) {
  return page.getByRole('article', { name: `Pedido #${numero}`, exact: true });
}

async function entrar(page: Page, rol: string, sucursales: { slug: string; nombre: string }[] = [CENTRO]) {
  await simularIdentidad(page, LA_ESQUINA);
  await simularLoginRestaurante(page, 'la-esquina', { nombreUsuario: 'ana', contrasena: 'Clave-123', rol });
  await simularMiSesion(page, 'la-esquina', { nombreUsuario: 'ana', rol, sucursales });
  await simularSucursales(page, 'la-esquina', [
    sucursal({ id: 's1', nombre: 'Centro', slug: 'centro' }),
    sucursal({ id: 's2', nombre: 'Norte', slug: 'norte' }),
  ]);
  await page.goto('/r/la-esquina/login');
  await page.getByLabel('Usuario').fill('ana');
  await page.getByLabel('Contraseña').fill('Clave-123');
  await page.getByRole('button', { name: 'Iniciar sesión' }).click();
  // Con varias sucursales el login lleva primero a elegir sucursal (feature 004).
  await expect(page).toHaveURL(
    sucursales.length > 1 ? /\/r\/la-esquina\/elegir-sucursal$/ : /\/r\/la-esquina\/inicio$/,
  );
}

async function abrirCocina(page: Page, pedidos: PedidoTableroSimulado[], acciones = [] as { status: number; title: string; detail: string }[]) {
  const api = await simularTableroCocina(page, 'la-esquina', 'centro', { pedidos, acciones, zonaHoraria: ZONA });
  const hub = await simularHub(page, 'la-esquina', 'centro');
  await entrar(page, 'cocinero');
  await page.goto('/r/la-esquina/tablero/cocina');
  await expect(page.getByRole('heading', { level: 1, name: 'Cocina' })).toBeVisible();
  return { api, hub };
}

test('017/RF-04: la vista Cocina muestra cada pedido con número, hora, canal, minutos, estado, líneas y opciones', async ({ page }) => {
  const creado41 = haceMinutos(12);
  await abrirCocina(page, [
    pedidoCocina({
      id: 'p41',
      numero: 41,
      canal: 'WhatsAppBot',
      estado: 'Confirmada',
      creadoEn: creado41,
      lineas: [
        {
          cantidad: 2,
          nombrePlatillo: 'Pozole rojo',
          nombreVariante: 'Grande',
          opciones: [
            { nombreGrupo: 'Salsa', nombreOpcion: 'Verde' },
            { nombreGrupo: 'Tortillas', nombreOpcion: 'Maíz' },
          ],
        },
        { cantidad: 1, nombrePlatillo: 'Agua de horchata', nombreVariante: 'Chica', opciones: [] },
      ],
    }),
    pedidoCocina({ id: 'p42', numero: 42, canal: 'Web', estado: 'EnPreparacion', creadoEn: haceMinutos(3) }),
  ]);

  const t41 = tarjeta(page, 41);
  await expect(t41).toContainText('#41');
  await expect(t41).toContainText(horaEnZona(creado41));
  await expect(t41).toContainText('WhatsApp');
  await expect(t41).toContainText('hace 12 min');
  await expect(t41).toContainText('Nuevo');
  await expect(t41).toContainText('2 × Pozole rojo Grande');
  await expect(t41).toContainText('Salsa: Verde');
  await expect(t41).toContainText('Tortillas: Maíz');
  await expect(t41).toContainText('1 × Agua de horchata Chica');
  await expect(t41.getByRole('button', { name: 'Iniciar preparación' })).toBeVisible();

  const t42 = tarjeta(page, 42);
  await expect(t42).toContainText('Web');
  await expect(t42).toContainText('hace 3 min');
  await expect(t42).toContainText('En preparación');
  await expect(t42.getByRole('button', { name: 'Lista' })).toBeVisible();

  // Orden por antigüedad: el más viejo primero.
  await expect(page.getByRole('article')).toHaveCount(2);
  await expect(page.getByRole('article').first()).toHaveAccessibleName('Pedido #41');
});

test('017/RF-04: sin pedidos muestra No hay pedidos por preparar', async ({ page }) => {
  await abrirCocina(page, []);

  await expect(page.getByText('No hay pedidos por preparar')).toBeVisible();
  await expect(page.getByRole('article')).toHaveCount(0);
});

test('017/RF-09: Iniciar preparación pasa la tarjeta a En preparación y Lista la saca de la vista', async ({ page }) => {
  const { api } = await abrirCocina(page, [pedidoCocina({ id: 'p41', numero: 41, creadoEn: haceMinutos(5) })]);

  await tarjeta(page, 41).getByRole('button', { name: 'Iniciar preparación' }).click();

  await expect(tarjeta(page, 41)).toContainText('En preparación');
  await tarjeta(page, 41).getByRole('button', { name: 'Lista' }).click();

  await expect(tarjeta(page, 41)).toHaveCount(0);
  await expect(page.getByText('No hay pedidos por preparar')).toBeVisible();
  expect(api.peticiones.filter((p) => p.metodo === 'POST')).toEqual([
    { metodo: 'POST', ruta: 'p41/preparacion' },
    { metodo: 'POST', ruta: 'p41/lista' },
  ]);
});

test('017/RF-09: un error del servidor se muestra en la tarjeta y recarga el tablero', async ({ page }) => {
  const { api } = await abrirCocina(
    page,
    [pedidoCocina({ id: 'p41', numero: 41, creadoEn: haceMinutos(5) })],
    [{ status: 400, title: 'Solicitud inválida', detail: 'El pedido no se puede pasar de En preparación a En preparación' }],
  );
  await expect(tarjeta(page, 41)).toBeVisible();
  const lecturasAntes = api.peticiones.filter((p) => p.ruta === 'cocina').length;

  await tarjeta(page, 41).getByRole('button', { name: 'Iniciar preparación' }).click();

  await expect(tarjeta(page, 41)).toContainText('El pedido no se puede pasar de En preparación a En preparación');
  await expect.poll(() => api.peticiones.filter((p) => p.ruta === 'cocina').length).toBeGreaterThan(lecturasAntes);
});

test('017/RF-05: con varias sucursales muestra el selector y recuerda la elegida; con una, entra directo', async ({ page }) => {
  await simularTableroCocina(page, 'la-esquina', 'centro', {
    pedidos: [pedidoCocina({ id: 'c1', numero: 11, creadoEn: haceMinutos(4) })],
    zonaHoraria: ZONA,
  });
  await simularTableroCocina(page, 'la-esquina', 'norte', {
    pedidos: [pedidoCocina({ id: 'n1', numero: 77, creadoEn: haceMinutos(4) })],
    zonaHoraria: ZONA,
  });
  await simularHub(page, 'la-esquina', 'centro');
  await simularHub(page, 'la-esquina', 'norte');
  await entrar(page, 'cocinero', [CENTRO, NORTE]);
  await page.goto('/r/la-esquina/tablero/cocina');

  await expect(page.getByLabel('Sucursal').locator('option')).toHaveText(['Centro', 'Norte']);
  await expect(tarjeta(page, 11)).toBeVisible();

  await page.getByLabel('Sucursal').selectOption({ label: 'Norte' });
  await expect(tarjeta(page, 77)).toBeVisible();
  await expect(tarjeta(page, 11)).toHaveCount(0);

  await page.reload();
  await expect(page.getByLabel('Sucursal')).toHaveValue('norte');
  await expect(tarjeta(page, 77)).toBeVisible();
});

test('017/RF-05: con una sola sucursal entra directo sin selector', async ({ page }) => {
  await abrirCocina(page, [pedidoCocina({ id: 'c1', numero: 11, creadoEn: haceMinutos(4) })]);

  await expect(tarjeta(page, 11)).toBeVisible();
  await expect(page.getByLabel('Sucursal')).toHaveCount(0);
});

test('017/RF-21: un aviso nuevo hace aparecer el pedido sin recargar', async ({ page }) => {
  const { api, hub } = await abrirCocina(page, []);
  await expect(page.getByText('No hay pedidos por preparar')).toBeVisible();

  api.agregar(pedidoCocina({ id: 'p50', numero: 50, creadoEn: haceMinutos(0) }));
  await hub.emitir('p50', 'nuevo');

  await expect(tarjeta(page, 50)).toBeVisible();
  await expect(page.getByText('No hay pedidos por preparar')).toHaveCount(0);
});

test('017/RF-21: al cortar la conexión muestra el aviso y al restaurarla recarga la lista', async ({ page }) => {
  const { api, hub } = await abrirCocina(page, [pedidoCocina({ id: 'p41', numero: 41, creadoEn: haceMinutos(5) })]);
  await expect(tarjeta(page, 41)).toBeVisible();
  await hub.emitir('p41', 'actualizado'); // espera a que la conexión esté lista

  await hub.cortar();
  await expect(page.getByText('Sin conexión en tiempo real. Reconectando…')).toBeVisible();

  // Pedido confirmado durante la caída: no llega aviso, pero debe aparecer al reconectar.
  api.agregar(pedidoCocina({ id: 'p60', numero: 60, creadoEn: haceMinutos(1) }));
  hub.restaurar();

  await expect(page.getByText('Sin conexión en tiempo real. Reconectando…')).toHaveCount(0, { timeout: 15_000 });
  await expect(tarjeta(page, 60)).toBeVisible();
  await expect(tarjeta(page, 41)).toBeVisible();
});

test('017/RF-22: Activar sonido cambia a Silenciar y se recuerda al recargar', async ({ page }) => {
  await abrirCocina(page, []);

  await page.getByRole('button', { name: 'Activar sonido' }).click();
  await expect(page.getByRole('button', { name: 'Silenciar' })).toBeVisible();

  await page.reload();
  await expect(page.getByRole('button', { name: 'Silenciar' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Activar sonido' })).toHaveCount(0);
});

test('017/RF-23: el inicio muestra Cocina al cocinero y no al cajero', async ({ page, context }) => {
  await simularTableroCocina(page, 'la-esquina', 'centro', { pedidos: [], zonaHoraria: ZONA });
  await simularHub(page, 'la-esquina', 'centro');
  await entrar(page, 'cocinero');

  await abrirSeccion(page, 'Cocina');
  await expect(page).toHaveURL(/\/r\/la-esquina\/tablero\/cocina$/);
  await expect(page.getByRole('heading', { level: 1, name: 'Cocina' })).toBeVisible();

  const otra = await context.newPage();
  await entrar(otra, 'cajero');
  await expect((await abrirMenu(otra)).getByRole('link', { name: 'Cocina', exact: true })).toHaveCount(0);
});

test('017/RNF-04: a 768 px las tarjetas y los botones caben sin desplazamiento horizontal y miden al menos 44 px', async ({ page }) => {
  await page.setViewportSize({ width: 768, height: 1024 });
  await abrirCocina(page, [
    pedidoCocina({
      id: 'p41',
      numero: 41,
      creadoEn: haceMinutos(5),
      lineas: [
        {
          cantidad: 3,
          nombrePlatillo: 'Enchiladas suizas con pollo deshebrado y crema',
          nombreVariante: 'Orden completa',
          opciones: [{ nombreGrupo: 'Instrucciones', nombreOpcion: 'Sin cebolla, salsa aparte y tortillas bien doradas' }],
        },
      ],
    }),
    pedidoCocina({ id: 'p42', numero: 42, estado: 'EnPreparacion', creadoEn: haceMinutos(2) }),
  ]);
  await expect(tarjeta(page, 41)).toBeVisible();

  const desborda = await page.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth);
  expect(desborda).toBe(false);

  for (const boton of [
    tarjeta(page, 41).getByRole('button', { name: 'Iniciar preparación' }),
    tarjeta(page, 42).getByRole('button', { name: 'Lista' }),
    page.getByRole('button', { name: 'Activar sonido' }),
  ]) {
    const caja = await boton.boundingBox();
    expect(caja!.height).toBeGreaterThanOrEqual(44);
  }
});
