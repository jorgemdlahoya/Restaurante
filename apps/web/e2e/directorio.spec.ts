import { expect, test, type Page } from '@playwright/test';
import { simularIdentidad, simularLoginRestaurante } from './apiSimulada';
import { simularDirectorio, sucursalDirectorio } from './apiSimuladaDirectorio';
import { simularMenu } from './apiSimuladaMenu';
import { simularSucursales, sucursal } from './apiSimuladaSucursales';
import { simularMiSesion } from './apiSimuladaUsuarios';

const LA_ESQUINA = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };

const CENTRO = sucursalDirectorio({ nombre: 'Centro', slug: 'centro', direccion: 'Av. Juárez 1' });
const NORTE = sucursalDirectorio({
  nombre: 'Norte',
  slug: 'norte',
  direccion: 'Calle 5 de Mayo 20',
  whatsApp: '+525598765432',
  abierta: false,
  estado: 'Cerrado · abre mañana a las 09:00',
});

function tarjeta(page: Page, nombre: string) {
  return page.getByRole('article', { name: nombre });
}

test('008/RF-05: la portada muestra las sucursales con su estado', async ({ page }) => {
  await simularIdentidad(page, LA_ESQUINA);
  await simularDirectorio(page, 'la-esquina', [CENTRO, NORTE]);
  await page.goto('/r/la-esquina');

  await expect(page).toHaveURL(/\/r\/la-esquina$/);
  await expect(page.getByRole('heading', { level: 1, name: 'Nuestras sucursales' })).toBeVisible();
  await expect(page.getByRole('article')).toHaveCount(2);
  await expect(page.getByRole('article').nth(0)).toContainText('Centro');
  await expect(page.getByRole('article').nth(1)).toContainText('Norte');

  const centro = tarjeta(page, 'Centro');
  await expect(centro).toContainText('Av. Juárez 1');
  await expect(centro).toContainText('Abierto');
  const whatsApp = centro.getByRole('link', { name: '+52 55 1234 5678' });
  await expect(whatsApp).toHaveAttribute('href', 'https://wa.me/525512345678?text=Hola');
  await expect(whatsApp).toHaveAttribute('target', '_blank');
  await expect(tarjeta(page, 'Norte')).toContainText('Cerrado · abre mañana a las 09:00');
});

test('008/RF-07: Pedir en línea lleva a la sucursal abierta y está deshabilitado en la cerrada', async ({ page }) => {
  await simularIdentidad(page, LA_ESQUINA);
  await simularDirectorio(page, 'la-esquina', [CENTRO, NORTE]);
  await page.goto('/r/la-esquina');

  await expect(tarjeta(page, 'Norte').getByRole('button', { name: 'Pedir en línea' })).toBeDisabled();
  await tarjeta(page, 'Centro').getByRole('link', { name: 'Pedir en línea' }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/s\/centro$/);
});

test('008/RF-08: sin sucursales activas se ve el aviso', async ({ page }) => {
  await simularIdentidad(page, LA_ESQUINA);
  await simularDirectorio(page, 'la-esquina', []);
  await page.goto('/r/la-esquina');

  await expect(page.getByText('Por ahora no hay sucursales disponibles.')).toBeVisible();
  await expect(page.getByRole('article')).toHaveCount(0);
});

test('008/RF-09: el enlace Acceso del personal lleva al login', async ({ page }) => {
  await simularIdentidad(page, LA_ESQUINA);
  await simularDirectorio(page, 'la-esquina', [CENTRO]);
  await page.goto('/r/la-esquina');

  await page.getByRole('link', { name: 'Acceso del personal' }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/login$/);
  await expect(page.getByLabel('Usuario')).toBeVisible();
});

test('008/RF-05: con sesión del personal la portada se ve y no envía token', async ({ page }) => {
  await simularIdentidad(page, LA_ESQUINA);
  await simularLoginRestaurante(page, 'la-esquina', {
    nombreUsuario: 'ana',
    contrasena: 'Clave-123',
    rol: 'administrador_general',
  });
  await simularMiSesion(page, 'la-esquina', {
    nombreUsuario: 'ana',
    rol: 'administrador_general',
    sucursales: [{ slug: 'centro', nombre: 'Centro' }],
  });
  await simularSucursales(page, 'la-esquina', [sucursal({ id: 's1', nombre: 'Centro', slug: 'centro' })]);
  const api = await simularDirectorio(page, 'la-esquina', [CENTRO]);
  await page.goto('/r/la-esquina/login');
  await page.getByLabel('Usuario').fill('ana');
  await page.getByLabel('Contraseña').fill('Clave-123');
  await page.getByRole('button', { name: 'Iniciar sesión' }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/inicio$/);

  await page.goto('/r/la-esquina');

  await expect(tarjeta(page, 'Centro')).toBeVisible();
  expect(api.peticiones.length).toBeGreaterThan(0);
  expect(api.peticiones.every((p) => p.autorizacion === undefined)).toBe(true);
});

// El aviso "El menú en línea estará disponible pronto" lo sustituye el menú de la 012 (012/RF-06).
test('008/RF-10: la página de una sucursal activa muestra su nombre y su WhatsApp', async ({ page }) => {
  await simularIdentidad(page, LA_ESQUINA);
  await simularDirectorio(page, 'la-esquina', [CENTRO, NORTE]);
  await simularMenu(page, 'la-esquina', 'centro', { categorias: [] });
  await page.goto('/r/la-esquina/s/centro');

  await expect(page.getByRole('heading', { level: 1, name: 'Centro' })).toBeVisible();
  const whatsApp = page.getByRole('link', { name: '+52 55 1234 5678' });
  await expect(whatsApp).toHaveAttribute('href', 'https://wa.me/525512345678?text=Hola');
  await expect(whatsApp).toHaveAttribute('target', '_blank');

  await page.getByRole('link', { name: 'Ver todas las sucursales' }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina$/);
  await expect(page.getByRole('heading', { level: 1, name: 'Nuestras sucursales' })).toBeVisible();
});

test('008/RF-11: una sucursal inexistente o inactiva vuelve al directorio con aviso', async ({ page }) => {
  await simularIdentidad(page, LA_ESQUINA);
  await simularDirectorio(page, 'la-esquina', [CENTRO]);
  await page.goto('/r/la-esquina/s/sur');

  await expect(page).toHaveURL(/\/r\/la-esquina$/);
  await expect(page.getByText('Esa sucursal no está disponible.')).toBeVisible();
  await expect(tarjeta(page, 'Centro')).toBeVisible();
});

// 033: con una paleta distinta de la de por defecto, "Pedir en línea" debe verse como el botón "Acento" de la vista previa.
const LA_ESQUINA_VERDE = {
  ...LA_ESQUINA,
  paleta: { acento: '#00B04F', fondo: '#FFFFFF', oscuro: '#111111' },
};

test('033/RF-01: Pedir en línea de la sucursal abierta usa el acento de fondo y el color de fondo en el texto, en negrita', async ({
  page,
}) => {
  await simularIdentidad(page, LA_ESQUINA_VERDE);
  await simularDirectorio(page, 'la-esquina', [CENTRO, NORTE]);
  await page.goto('/r/la-esquina');

  const pedir = tarjeta(page, 'Centro').getByRole('link', { name: 'Pedir en línea' });
  await expect(pedir).toHaveCSS('background-color', 'rgb(0, 176, 79)');
  await expect(pedir).toHaveCSS('color', 'rgb(255, 255, 255)');
  await expect(pedir).toHaveCSS('font-weight', '700');
});

test('033/RF-02: Pedir en línea de la sucursal cerrada está deshabilitado con los mismos colores', async ({ page }) => {
  await simularIdentidad(page, LA_ESQUINA_VERDE);
  await simularDirectorio(page, 'la-esquina', [CENTRO, NORTE]);
  await page.goto('/r/la-esquina');

  const pedir = tarjeta(page, 'Norte').getByRole('button', { name: 'Pedir en línea' });
  await expect(pedir).toBeDisabled();
  await expect(pedir).toHaveCSS('background-color', 'rgb(0, 176, 79)');
  await expect(pedir).toHaveCSS('color', 'rgb(255, 255, 255)');
});
