import { expect, test, type Page } from '@playwright/test';
import { simularIdentidad } from './apiSimulada';
import { aviso, simularAviso, type AvisoSimulado } from './apiSimuladaAviso';
import { simularDirectorio, sucursalDirectorio } from './apiSimuladaDirectorio';
import { simularMenu } from './apiSimuladaMenu';

// Feature 014: aviso de privacidad por restaurante.

const LA_ESQUINA = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };

async function abrir(page: Page, respuesta: AvisoSimulado | { estado: number } = aviso()) {
  await simularIdentidad(page, LA_ESQUINA);
  const api = await simularAviso(page, 'la-esquina', respuesta);
  await page.goto('/r/la-esquina/aviso-de-privacidad');
  return api;
}

test('014/RF-08: la página muestra título, fecha, responsable y secciones', async ({ page }) => {
  const api = await abrir(page);

  await expect(page.getByRole('heading', { level: 1, name: 'Aviso de Privacidad' })).toBeVisible();
  await expect(page.getByText('Última actualización: 10 de noviembre de 2026')).toBeVisible();
  for (const texto of [
    'La Esquina S.A. de C.V.',
    'Av. Juárez 1, Centro',
    'privacidad@laesquina.test',
    '+52 55 1234 5678',
  ]) {
    await expect(page.getByText(texto, { exact: true })).toBeVisible();
  }
  const secciones = page.getByRole('heading', { level: 2 });
  await expect(secciones).toContainText(['Datos personales que recabamos', 'Finalidades del tratamiento']);
  await expect(page.getByText('Identificar y gestionar su pedido.')).toBeVisible();
  await expect(page.getByText('Avisarle cuando su orden esté lista.')).toBeVisible();
  expect(api.peticiones.length).toBeGreaterThan(0);
  expect(api.peticiones.every((p) => p.autorizacion === undefined)).toBe(true);
});

test('014/RF-08: sin nombre comercial ni teléfono no se muestran', async ({ page }) => {
  const base = aviso();
  await abrir(page, aviso({ responsable: { ...base.responsable, nombreComercial: null, telefonoContacto: null } }));

  await expect(page.getByText('La Esquina S.A. de C.V.', { exact: true })).toBeVisible();
  await expect(page.getByText('+52 55 1234 5678')).toHaveCount(0);
});

test('014/RF-09: aviso no disponible y error de carga', async ({ page }) => {
  await abrir(page, { estado: 404 });
  await expect(page.getByText('Aviso de privacidad no disponible')).toBeVisible();
});

test('014/RF-09: un error del servidor muestra el aviso de error', async ({ page }) => {
  await abrir(page, { estado: 500 });
  await expect(page.getByText('No se pudo cargar el aviso de privacidad. Inténtalo de nuevo.')).toBeVisible();
});

// T-05: enlace al aviso en las páginas públicas.

test('014/RF-10: el directorio, la sucursal y Tu pedido enlazan al aviso', async ({ page }) => {
  await simularIdentidad(page, LA_ESQUINA);
  await simularDirectorio(page, 'la-esquina', [sucursalDirectorio({ nombre: 'Centro', slug: 'centro' })]);
  await simularMenu(page, 'la-esquina', 'centro', { categorias: [] });
  await simularAviso(page, 'la-esquina', aviso());

  for (const ruta of ['/r/la-esquina', '/r/la-esquina/s/centro', '/r/la-esquina/s/centro/pedido']) {
    await page.goto(ruta);
    const enlace = page.getByRole('link', { name: 'Aviso de privacidad', exact: true });
    await expect(enlace).toBeVisible();
    await expect(enlace).toHaveAttribute('href', '/r/la-esquina/aviso-de-privacidad');
  }

  await page.getByRole('link', { name: 'Aviso de privacidad', exact: true }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/aviso-de-privacidad$/);
  await expect(page.getByRole('heading', { level: 1, name: 'Aviso de Privacidad' })).toBeVisible();

  await page.goto('/r/la-esquina');
  await expect(page.getByRole('link', { name: 'Acceso del personal' })).toBeVisible();
});
