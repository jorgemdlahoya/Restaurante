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

test('012/RF-07: un platillo configurable muestra Desde y el aviso, sin cantidad', async ({ page }) => {
  await abrir(page);

  await expect(tarjeta(page, 'Pozole')).toContainText('Con tostadas');
  await expect(tarjeta(page, 'Pozole')).toContainText('Desde $95.00');
  await expect(tarjeta(page, 'Pozole')).toContainText('Pronto podrás elegirlo en línea');
  await expect(tarjeta(page, 'Pozole').getByRole('button')).toHaveCount(0);
  await expect(tarjeta(page, 'Taco de pastor')).not.toContainText('Pronto podrás elegirlo en línea');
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
