import { expect, test, type Page } from '@playwright/test';
import { simularIdentidad, simularLoginRestaurante } from './apiSimulada';
import { simularSucursales, sucursal } from './apiSimuladaSucursales';
import { CENTRO_ASIGNADA, simularMiSesion, simularUsuarios, usuario } from './apiSimuladaUsuarios';
import { abrirMenu, abrirSeccion } from './navegacion';

const LA_ESQUINA = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };
const CENTRO = sucursal({ id: 's1', nombre: 'Centro', slug: 'centro', direccion: 'Av. Juárez 1', prefijo: 'A' });
const TODAS = ['Inicio', 'Sucursales', 'Menú', 'Modificadores', 'Agotados', 'Cocina', 'Caja', 'Impresoras', 'Usuarios'];

async function entrar(page: Page, rol = 'administrador_general') {
  await simularIdentidad(page, LA_ESQUINA);
  await simularLoginRestaurante(page, 'la-esquina', { nombreUsuario: 'ana', contrasena: 'Clave-123', rol });
  await simularMiSesion(page, 'la-esquina', {
    nombreUsuario: 'ana',
    rol,
    sucursales: [{ slug: CENTRO_ASIGNADA.slug, nombre: CENTRO_ASIGNADA.nombre }],
  });
  await page.goto('/r/la-esquina/login');
  await page.getByLabel('Usuario').fill('ana');
  await page.getByLabel('Contraseña').fill('Clave-123');
  await page.getByRole('button', { name: 'Iniciar sesión' }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/inicio$/);
}

function nombresDeEnlaces(menu: ReturnType<Page['getByRole']>) {
  return menu.getByRole('navigation', { name: 'Secciones' }).getByRole('link').allTextContents();
}

test('032/RF-08: Inicio ya no muestra botones de secciones y remite al menú', async ({ page }) => {
  await entrar(page);

  await expect(page.getByRole('heading', { level: 1, name: 'Inicio' })).toBeVisible();
  await expect(page.getByText('Abre el menú para ver las secciones.')).toBeVisible();
  for (const nombre of TODAS.slice(1)) {
    await expect(page.getByRole('link', { name: nombre, exact: true })).toHaveCount(0);
  }
});

test('032/RF-02: el administrador general abre el menú desde Inicio y va a Sucursales', async ({ page }) => {
  await simularSucursales(page, 'la-esquina', [CENTRO]);
  await entrar(page);

  const menu = await abrirMenu(page);
  await expect(menu.getByText('La Esquina')).toBeVisible();
  expect(await nombresDeEnlaces(menu)).toEqual(TODAS);
  await expect(menu.getByRole('separator')).toHaveCount(1);

  await menu.getByRole('link', { name: 'Sucursales', exact: true }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/sucursales$/);
  await expect(page.getByRole('heading', { level: 1, name: 'Sucursales' })).toBeVisible();
  await expect(menu).toBeHidden();
});

test('032/RF-04: en Sucursales, el menú marca Sucursales como actual', async ({ page }) => {
  await simularSucursales(page, 'la-esquina', [CENTRO]);
  await entrar(page);
  await abrirSeccion(page, 'Sucursales');

  const menu = await abrirMenu(page);
  await expect(menu.getByRole('link', { name: 'Sucursales', exact: true })).toHaveAttribute('aria-current', 'page');
  await expect(menu.locator('[aria-current="page"]')).toHaveCount(1);
});

test('032/RF-05: desde Sucursales pasa a Usuarios sin volver a Inicio', async ({ page }) => {
  await simularSucursales(page, 'la-esquina', [CENTRO]);
  await simularUsuarios(page, 'la-esquina', [usuario({ id: 'u2', nombreUsuario: 'maria', rol: 'cajero' })], [CENTRO_ASIGNADA]);
  await entrar(page);
  await abrirSeccion(page, 'Sucursales');
  await expect(page.getByRole('heading', { level: 1, name: 'Sucursales' })).toBeVisible();

  await abrirSeccion(page, 'Usuarios');
  await expect(page).toHaveURL(/\/r\/la-esquina\/usuarios$/);
  await expect(page.getByRole('heading', { level: 1, name: 'Usuarios' })).toBeVisible();
});

test('032/RF-03: un cajero sólo ve Inicio, Agotados y Caja en el menú', async ({ page }) => {
  await entrar(page, 'cajero');

  const menu = await abrirMenu(page);
  expect(await nombresDeEnlaces(menu)).toEqual(['Inicio', 'Agotados', 'Caja']);
});

test('032/RF-06: Esc y el clic fuera cierran el menú sin cambiar de pantalla', async ({ page }) => {
  await entrar(page);
  const abrir = page.getByRole('button', { name: 'Abrir menú' });

  const menu = await abrirMenu(page);
  await page.keyboard.press('Escape');
  await expect(menu).toBeHidden();
  await expect(abrir).toBeFocused();
  await expect(abrir).toHaveAttribute('aria-expanded', 'false');

  await abrirMenu(page);
  const ventana = page.viewportSize()!;
  await page.mouse.click(ventana.width - 10, ventana.height / 2);
  await expect(menu).toBeHidden();
  await expect(abrir).toBeFocused();

  await abrirMenu(page);
  await menu.getByRole('button', { name: 'Cerrar menú' }).click();
  await expect(menu).toBeHidden();
  await expect(abrir).toBeFocused();
  await expect(page).toHaveURL(/\/r\/la-esquina\/inicio$/);
});

test('032/RF-07: con el menú abierto el foco empieza en «Cerrar menú» y no sale del panel', async ({ page }) => {
  await entrar(page);

  const menu = await abrirMenu(page);
  await expect(menu.getByRole('button', { name: 'Cerrar menú' })).toBeFocused();
  for (let i = 0; i < TODAS.length + 2; i++) {
    await page.keyboard.press('Tab');
    expect(await menu.evaluate((panel) => panel.contains(document.activeElement))).toBe(true);
  }
});

test('032/RF-01: el botón «Abrir menú» está a la izquierda del nombre del restaurante en cada pantalla', async ({
  page,
}) => {
  await simularSucursales(page, 'la-esquina', [CENTRO]);
  await entrar(page);
  const encabezado = page.getByRole('banner');

  for (const ruta of ['/r/la-esquina/inicio', '/r/la-esquina/sucursales']) {
    await page.goto(ruta);
    const boton = encabezado.getByRole('button', { name: 'Abrir menú' });
    await expect(boton).toHaveAttribute('aria-expanded', 'false');
    const cajaBoton = (await boton.boundingBox())!;
    const cajaNombre = (await encabezado.getByText('La Esquina').boundingBox())!;
    expect(cajaBoton.x + cajaBoton.width).toBeLessThanOrEqual(cajaNombre.x);
  }
});

test('032/RF-01: a 320 px de ancho el panel cabe sin desplazamiento horizontal', async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 640 });
  await entrar(page);

  const menu = await abrirMenu(page);
  const caja = (await menu.boundingBox())!;
  expect(caja.x).toBe(0);
  expect(caja.width).toBeLessThanOrEqual(320);
  const desborda = await page.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth);
  expect(desborda).toBe(false);
});

test('032/RF-02: las opciones del menú miden al menos 44 px de alto (RNF-03)', async ({ page }) => {
  await entrar(page);

  const menu = await abrirMenu(page);
  for (const enlace of await menu.getByRole('link').all()) {
    expect((await enlace.boundingBox())!.height).toBeGreaterThanOrEqual(44);
  }
  expect((await menu.getByRole('button', { name: 'Cerrar menú' }).boundingBox())!.height).toBeGreaterThanOrEqual(44);
});
