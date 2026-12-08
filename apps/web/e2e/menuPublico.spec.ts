import { expect, test, type Page } from '@playwright/test';
import { simularIdentidad } from './apiSimulada';
import { simularDirectorio, sucursalDirectorio } from './apiSimuladaDirectorio';
import { platilloConfigurable, platilloSimple, simularMenu, type MenuPublicoSimulado } from './apiSimuladaMenu';

// Feature 012: catálogo y cotizador del menú público de una sucursal.

const LA_ESQUINA = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };

const CENTRO = sucursalDirectorio({ nombre: 'Centro', slug: 'centro' });
const NORTE = sucursalDirectorio({
  nombre: 'Norte',
  slug: 'norte',
  whatsApp: '+525598765432',
  abierta: false,
  estado: 'Cerrado · abre mañana a las 09:00',
});

const AGUA = platilloSimple({ id: 'p1', nombre: 'Agua de jamaica', precio: 33.33, descripcion: 'Natural, de temporada' });
const TACO = platilloSimple({ id: 'p2', nombre: 'Taco de pastor', precio: 45 });
const POZOLE = platilloConfigurable({ id: 'p3', nombre: 'Pozole', precioDesde: 95, descripcion: 'Con tostadas' });

const MENU: MenuPublicoSimulado = {
  categorias: [
    { id: 'c1', nombre: 'Bebidas', platillos: [AGUA] },
    { id: 'c2', nombre: 'Antojitos', platillos: [TACO, POZOLE] },
  ],
};

async function abrir(page: Page, sucursal = 'centro', menu: MenuPublicoSimulado | { estado: number } = MENU) {
  await simularIdentidad(page, LA_ESQUINA);
  await simularDirectorio(page, 'la-esquina', [CENTRO, NORTE]);
  const api = await simularMenu(page, 'la-esquina', sucursal, menu);
  await page.goto(`/r/la-esquina/s/${sucursal}`);
  return api;
}

function tarjeta(page: Page, nombre: string) {
  return page.getByRole('article', { name: nombre });
}

test('012/RF-06: la página de la sucursal muestra el menú por categorías', async ({ page }) => {
  const api = await abrir(page);

  await expect(page.getByRole('heading', { level: 1, name: 'Centro' })).toBeVisible();
  const categorias = page.getByRole('heading', { level: 2 });
  await expect(categorias).toHaveText(['Bebidas', 'Antojitos']);
  await expect(tarjeta(page, 'Agua de jamaica')).toContainText('Natural, de temporada');
  await expect(tarjeta(page, 'Agua de jamaica')).toContainText('$33.33');
  await expect(tarjeta(page, 'Taco de pastor')).toContainText('$45.00');
  await expect(page.getByText('El menú en línea estará disponible pronto')).toHaveCount(0);
  expect(api.peticiones.length).toBeGreaterThan(0);
  expect(api.peticiones.every((p) => p.autorizacion === undefined)).toBe(true);
});

// La 013 sustituye "Pronto podrás elegirlo en línea" por el botón "Elegir" (013/RF-04).
test('012/RF-07: un platillo configurable muestra Desde y el botón Elegir, sin cantidad', async ({ page }) => {
  await abrir(page);

  await expect(tarjeta(page, 'Pozole')).toContainText('Con tostadas');
  await expect(tarjeta(page, 'Pozole')).toContainText('Desde $95.00');
  await expect(tarjeta(page, 'Pozole').getByRole('button')).toHaveCount(1);
  await expect(tarjeta(page, 'Pozole').getByRole('button', { name: 'Elegir Pozole' })).toBeVisible();
  await expect(page.getByText('Pronto podrás elegirlo en línea')).toHaveCount(0);
  await expect(tarjeta(page, 'Taco de pastor').getByRole('button', { name: /Elegir/ })).toHaveCount(0);
});

test('012/RF-08: menú vacío y error de carga', async ({ page }) => {
  const api = await abrir(page, 'centro', { categorias: [] });
  await expect(page.getByText('Por ahora no hay platillos disponibles en esta sucursal.')).toBeVisible();

  api.fijar({ estado: 500 });
  await page.reload();
  await expect(page.getByText('No se pudo cargar el menú. Inténtalo de nuevo.')).toBeVisible();
  await expect(page.getByRole('heading', { level: 1, name: 'Centro' })).toBeVisible();
});

test('012/RF-09: una sucursal cerrada muestra su estado', async ({ page }) => {
  await abrir(page, 'norte');

  await expect(page.getByRole('heading', { level: 1, name: 'Norte' })).toBeVisible();
  await expect(page.getByRole('status').filter({ hasText: 'Cerrado · abre mañana a las 09:00' })).toBeVisible();
  await expect(tarjeta(page, 'Agua de jamaica')).toBeVisible();
});

test('012/RF-10: una sucursal que no está en el directorio vuelve al directorio con el aviso', async ({ page }) => {
  await abrir(page, 'sur', { estado: 404 });

  await expect(page).toHaveURL(/\/r\/la-esquina$/);
  await expect(page.getByText('Esa sucursal no está disponible.')).toBeVisible();
});

// T-06: cotizador.

/** Deja un carrito guardado en la pestaña antes de la primera carga (sólo una vez, para no pisar recargas). */
async function precargarCarrito(page: Page, sucursal: string, carrito: Record<string, number>) {
  await page.addInitScript(
    ({ clave, valor }) => {
      if (!sessionStorage.getItem('__precargado')) {
        sessionStorage.setItem(clave, valor);
        sessionStorage.setItem('__precargado', '1');
      }
    },
    { clave: `carrito:la-esquina:${sucursal}`, valor: JSON.stringify(carrito) },
  );
}

function agregar(page: Page, nombre: string) {
  return page.getByRole('button', { name: `Agregar uno de ${nombre}` });
}

function quitar(page: Page, nombre: string) {
  return page.getByRole('button', { name: `Quitar uno de ${nombre}` });
}

function continuar(page: Page) {
  return page.getByRole('button', { name: 'Continuar' });
}

test('012/RF-11: más se detiene en 99 y menos no baja de 0', async ({ page }) => {
  await abrir(page);
  await expect(tarjeta(page, 'Agua de jamaica').getByText('0', { exact: true })).toBeVisible();
  await expect(quitar(page, 'Agua de jamaica')).toBeDisabled();

  await agregar(page, 'Agua de jamaica').click();
  await expect(tarjeta(page, 'Agua de jamaica').getByText('1', { exact: true })).toBeVisible();
  await quitar(page, 'Agua de jamaica').click();
  await expect(tarjeta(page, 'Agua de jamaica').getByText('0', { exact: true })).toBeVisible();
});

test('012/RF-11: con 98 guardados, más llega a 99 y se deshabilita', async ({ page }) => {
  await precargarCarrito(page, 'centro', { 'v-p1': 98 });
  await abrir(page);

  await agregar(page, 'Agua de jamaica').click();
  await expect(tarjeta(page, 'Agua de jamaica').getByText('99', { exact: true })).toBeVisible();
  await expect(agregar(page, 'Agua de jamaica')).toBeDisabled();
  await expect(page.getByText('99 artículos')).toBeVisible();
});

test('012/RF-12: el total y los artículos se actualizan al momento', async ({ page }) => {
  await abrir(page);
  await expect(page.getByText('Total a pagar')).toBeVisible();
  await expect(page.getByText('0 artículos')).toBeVisible();

  for (let i = 0; i < 3; i++) await agregar(page, 'Agua de jamaica').click();
  await expect(page.getByText('$99.99')).toBeVisible();
  await expect(page.getByText('3 artículos')).toBeVisible();

  await agregar(page, 'Taco de pastor').click();
  await expect(page.getByText('$144.99')).toBeVisible();
  await expect(page.getByText('4 artículos')).toBeVisible();

  for (let i = 0; i < 3; i++) await quitar(page, 'Agua de jamaica').click();
  await expect(page.getByText('1 artículo', { exact: true })).toBeVisible();
  await expect(page.getByText('Total a pagar')).toBeVisible();
});

test('012/RF-13: Continuar se habilita con un artículo de $0.00', async ({ page }) => {
  const refill = platilloSimple({ id: 'p9', nombre: 'Refill de café', precio: 0 });
  await abrir(page, 'centro', { categorias: [{ id: 'c1', nombre: 'Bebidas', platillos: [refill] }] });
  await expect(continuar(page)).toBeDisabled();

  await agregar(page, 'Refill de café').click();
  await expect(page.getByText('1 artículo', { exact: true })).toBeVisible();
  await expect(page.getByText('$0.00').last()).toBeVisible();
  await expect(continuar(page)).toBeEnabled();

  await continuar(page).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/s\/centro\/pedido$/);
});

test('012/RF-09: con la sucursal cerrada los controles y Continuar están deshabilitados', async ({ page }) => {
  await precargarCarrito(page, 'norte', { 'v-p1': 2 });
  await abrir(page, 'norte');

  await expect(agregar(page, 'Agua de jamaica')).toBeDisabled();
  await expect(quitar(page, 'Agua de jamaica')).toBeDisabled();
  await expect(agregar(page, 'Taco de pastor')).toBeDisabled();
  await expect(tarjeta(page, 'Agua de jamaica').getByText('2', { exact: true })).toBeVisible();
  await expect(page.getByText('2 artículos')).toBeVisible();
  await expect(continuar(page)).toBeDisabled();
});

test('012/RF-14: al recargar se conservan las cantidades y otra sucursal no las ve', async ({ page }) => {
  await simularMenu(page, 'la-esquina', 'norte', MENU);
  await abrir(page);

  await agregar(page, 'Agua de jamaica').click();
  await agregar(page, 'Agua de jamaica').click();
  await expect(page.getByText('2 artículos')).toBeVisible();

  await page.reload();
  await expect(tarjeta(page, 'Agua de jamaica').getByText('2', { exact: true })).toBeVisible();
  await expect(page.getByText('$66.66')).toBeVisible();

  await page.goto('/r/la-esquina/s/norte');
  await expect(page.getByRole('heading', { level: 1, name: 'Norte' })).toBeVisible();
  await expect(tarjeta(page, 'Agua de jamaica').getByText('0', { exact: true })).toBeVisible();
  await expect(page.getByText('0 artículos')).toBeVisible();

  await page.goto('/r/la-esquina/s/centro');
  await expect(tarjeta(page, 'Agua de jamaica').getByText('2', { exact: true })).toBeVisible();
});

test('012/RF-15: un platillo guardado que ya no está a la venta se quita con el aviso', async ({ page }) => {
  // v-pozole era simple y ahora el Pozole es configurable; v-viejo ya no existe en el menú.
  await precargarCarrito(page, 'centro', { 'v-p1': 2, 'v-pozole': 1, 'v-viejo': 3 });
  await abrir(page);

  await expect(page.getByText('Algunos platillos ya no están disponibles y se quitaron de tu pedido.')).toBeVisible();
  await expect(tarjeta(page, 'Agua de jamaica').getByText('2', { exact: true })).toBeVisible();
  await expect(page.getByText('2 artículos')).toBeVisible();
  await expect(page.getByText('$66.66')).toBeVisible();

  await page.reload();
  await expect(page.getByText('Algunos platillos ya no están disponibles y se quitaron de tu pedido.')).toHaveCount(0);
  await expect(page.getByText('2 artículos')).toBeVisible();
});

// T-07: Tu pedido.

function linea(page: Page, nombre: string) {
  return page.getByRole('row').filter({ has: page.getByRole('cell', { name: nombre, exact: true }) });
}

test('012/RF-16: Continuar abre Tu pedido con líneas, subtotales y total', async ({ page }) => {
  await abrir(page);
  for (let i = 0; i < 3; i++) await agregar(page, 'Agua de jamaica').click();
  await agregar(page, 'Taco de pastor').click();
  await continuar(page).click();

  await expect(page).toHaveURL(/\/r\/la-esquina\/s\/centro\/pedido$/);
  await expect(page.getByRole('heading', { level: 1, name: 'Tu pedido' })).toBeVisible();
  await expect(linea(page, 'Agua de jamaica')).toContainText('3');
  await expect(linea(page, 'Agua de jamaica')).toContainText('$33.33');
  await expect(linea(page, 'Agua de jamaica')).toContainText('$99.99');
  await expect(linea(page, 'Taco de pastor')).toContainText('$45.00');
  await expect(page.getByText('$144.99')).toBeVisible();
});

test('012/RF-17: Tu pedido ofrece Seguir pidiendo y el WhatsApp de la sucursal', async ({ page }) => {
  await abrir(page);
  await agregar(page, 'Agua de jamaica').click();
  await agregar(page, 'Agua de jamaica').click();
  await continuar(page).click();

  // 015/RF-13 sustituye el aviso "Muy pronto podrás enviar tu pedido desde aquí" por el formulario; el WhatsApp sigue.
  await expect(page.getByText('Muy pronto podrás enviar tu pedido desde aquí')).toHaveCount(0);
  const whatsApp = page.getByRole('link', { name: '+52 55 1234 5678' });
  await expect(whatsApp).toHaveAttribute('href', 'https://wa.me/525512345678?text=Hola');

  await page.getByRole('link', { name: 'Seguir pidiendo' }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/s\/centro$/);
  await expect(tarjeta(page, 'Agua de jamaica').getByText('2', { exact: true })).toBeVisible();
});

test('012/RF-18: sin artículos muestra Tu pedido está vacío', async ({ page }) => {
  await abrir(page);
  await page.goto('/r/la-esquina/s/centro/pedido');

  await expect(page.getByText('Tu pedido está vacío')).toBeVisible();
  await expect(page.getByRole('row')).toHaveCount(0);
  await page.getByRole('link', { name: 'Ver el menú' }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/s\/centro$/);
});

test('012/RF-18: Tu pedido de una sucursal que no existe vuelve al directorio', async ({ page }) => {
  await simularIdentidad(page, LA_ESQUINA);
  await simularDirectorio(page, 'la-esquina', [CENTRO]);
  await page.goto('/r/la-esquina/s/sur/pedido');

  await expect(page).toHaveURL(/\/r\/la-esquina$/);
  await expect(page.getByText('Esa sucursal no está disponible.')).toBeVisible();
});
